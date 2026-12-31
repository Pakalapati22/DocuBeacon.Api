using System.Runtime.InteropServices;
using DocuBeacon.Api.Models;
using Microsoft.Data.Sqlite;

namespace DocuBeacon.Api.Services;

/// <summary>
/// Stores chunks with their embeddings in a SQLite file, so documents survive a restart.
/// Safe for concurrent requests: each call uses its own connection.
/// </summary>
public class VectorStore
{
    private readonly string _connectionString;
    private readonly string _embeddingModel;

    /// <summary>Opens the database file, and creates it when it doesn't exist yet.</summary>
    /// <exception cref="InvalidOperationException">The stored chunks were embedded with another model.</exception>
    public VectorStore(string databasePath, string embeddingModel)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(databasePath))!);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = databasePath }.ToString();
        _embeddingModel = embeddingModel;

        using var connection = Open();
        using var create = connection.CreateCommand();
        create.CommandText = """
            CREATE TABLE IF NOT EXISTS chunks (
                id INTEGER PRIMARY KEY,
                document_id TEXT NOT NULL,
                file_name TEXT,
                page INTEGER,
                text TEXT NOT NULL,
                vector BLOB NOT NULL,
                embedding_model TEXT NOT NULL
            )
            """;
        create.ExecuteNonQuery();

        RequireSameModel(connection, databasePath);
    }

    public int Count
    {
        get
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM chunks";
            return Convert.ToInt32(command.ExecuteScalar());
        }
    }

    public void Add(DocumentChunk chunk) => AddRange([chunk]);

    public void AddRange(IReadOnlyCollection<DocumentChunk> chunks)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        Insert(connection, transaction, chunks);
        transaction.Commit();
    }

    /// <summary>
    /// Stores each file's chunks in place of any earlier upload with the same name. Either all files are stored or none.
    /// Returns, for each file, whether an earlier upload was replaced.
    /// </summary>
    public List<bool> ReplaceFiles(IEnumerable<(string FileName, IReadOnlyCollection<DocumentChunk> Chunks)> files)
    {
        using var connection = Open();
        // SQLite's own case-insensitive comparison only covers ASCII letters.
        connection.CreateFunction("same_name", (string? a, string? b) =>
            string.Equals(a, b, StringComparison.OrdinalIgnoreCase));
        using var transaction = connection.BeginTransaction();

        var replaced = new List<bool>();
        foreach (var (fileName, chunks) in files)
        {
            using var delete = connection.CreateCommand();
            delete.Transaction = transaction;
            delete.CommandText = "DELETE FROM chunks WHERE same_name(file_name, $fileName)";
            delete.Parameters.AddWithValue("$fileName", fileName);
            replaced.Add(delete.ExecuteNonQuery() > 0);

            Insert(connection, transaction, chunks);
        }

        transaction.Commit();
        return replaced;
    }

    public List<DocumentSummary> ListDocuments()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT document_id, file_name, COUNT(*)
            FROM chunks
            GROUP BY document_id, file_name
            ORDER BY MIN(id)
            """;

        using var reader = command.ExecuteReader();
        var documents = new List<DocumentSummary>();
        while (reader.Read())
        {
            documents.Add(new DocumentSummary(
                reader.GetGuid(0), reader.IsDBNull(1) ? null : reader.GetString(1), reader.GetInt32(2)));
        }

        return documents;
    }

    /// <summary>Removes a document with all its chunks. Returns false when there is no document with this id.</summary>
    public bool RemoveDocument(Guid documentId)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        // By default SQLite may leave deleted text readable in the file. secure_delete overwrites it.
        command.CommandText = "PRAGMA secure_delete = ON; DELETE FROM chunks WHERE document_id = $documentId";
        command.Parameters.AddWithValue("$documentId", documentId);
        return command.ExecuteNonQuery() > 0;
    }

    public List<(DocumentChunk Chunk, float Score)> Search(ReadOnlyMemory<float> query, int topK)
    {
        using var connection = Open();
        connection.CreateFunction("similarity", (byte[] vector) => CosineSimilarity(query.Span, ToVector(vector)));

        // The inner query ranks ids only, so that SQLite doesn't sort every text and vector.
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT c.text, c.vector, c.document_id, c.file_name, c.page, best.score
            FROM (SELECT id, similarity(vector) AS score FROM chunks ORDER BY score DESC, id LIMIT $topK) best
            JOIN chunks c ON c.id = best.id
            ORDER BY best.score DESC, c.id
            """;
        command.Parameters.AddWithValue("$topK", topK);

        using var reader = command.ExecuteReader();
        var results = new List<(DocumentChunk, float)>();
        while (reader.Read())
        {
            var chunk = new DocumentChunk(
                reader.GetString(0),
                ToVector(reader.GetFieldValue<byte[]>(1)).ToArray(),
                reader.GetGuid(2),
                reader.IsDBNull(3) ? null : reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetInt32(4));
            results.Add((chunk, reader.GetFloat(5)));
        }

        return results;
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }

    private void Insert(
        SqliteConnection connection, SqliteTransaction transaction, IReadOnlyCollection<DocumentChunk> chunks)
    {
        foreach (var chunk in chunks)
        {
            using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText = """
                INSERT INTO chunks (document_id, file_name, page, text, vector, embedding_model)
                VALUES ($documentId, $fileName, $page, $text, $vector, $model)
                """;
            insert.Parameters.AddWithValue("$documentId", chunk.DocumentId);
            insert.Parameters.AddWithValue("$fileName", (object?)chunk.FileName ?? DBNull.Value);
            insert.Parameters.AddWithValue("$page", (object?)chunk.Page ?? DBNull.Value);
            insert.Parameters.AddWithValue("$text", chunk.Text);
            insert.Parameters.AddWithValue("$vector", MemoryMarshal.AsBytes(chunk.Vector.Span).ToArray());
            insert.Parameters.AddWithValue("$model", _embeddingModel);
            insert.ExecuteNonQuery();
        }
    }

    /// <summary>Vectors from different models can't be compared, so stop instead of returning wrong matches.</summary>
    private void RequireSameModel(SqliteConnection connection, string databasePath)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT embedding_model FROM chunks WHERE embedding_model <> $model LIMIT 1";
        command.Parameters.AddWithValue("$model", _embeddingModel);

        if (command.ExecuteScalar() is string storedModel)
        {
            throw new InvalidOperationException(
                $"The documents in \"{databasePath}\" were embedded with \"{storedModel}\", but Ollama:EmbeddingModel is "
                + $"\"{_embeddingModel}\". Change the setting back, or delete the file and upload the documents again.");
        }
    }

    private static ReadOnlySpan<float> ToVector(byte[] bytes) => MemoryMarshal.Cast<byte, float>(bytes);

    private static float CosineSimilarity(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        float dot = 0, normA = 0, normB = 0;
        for (var i = 0; i < a.Length; i++)
        {
            dot += a[i] * b[i];
            normA += a[i] * a[i];
            normB += b[i] * b[i];
        }

        // A zero vector has no direction. Without this the score is NaN, which JSON can't represent.
        if (normA == 0 || normB == 0)
        {
            return 0;
        }

        return dot / (MathF.Sqrt(normA) * MathF.Sqrt(normB));
    }
}

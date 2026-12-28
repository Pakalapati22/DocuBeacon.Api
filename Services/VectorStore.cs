using DocuBeacon.Api.Models;

namespace DocuBeacon.Api.Services;

/// <summary>
/// In-memory vector store, safe for concurrent requests. Later this moves to a real vector database.
/// </summary>
public class VectorStore
{
    private readonly Lock _lock = new();
    private readonly List<DocumentChunk> _chunks = [];

    public int Count
    {
        get
        {
            lock (_lock)
            {
                return _chunks.Count;
            }
        }
    }

    public void Add(DocumentChunk chunk) => AddRange([chunk]);

    public void AddRange(IReadOnlyCollection<DocumentChunk> chunks)
    {
        lock (_lock)
        {
            _chunks.AddRange(chunks);
        }
    }

    /// <summary>
    /// Stores a file's chunks in place of any earlier upload with the same name.
    /// Returns true when an earlier upload was replaced.
    /// </summary>
    public bool ReplaceFile(string fileName, IReadOnlyCollection<DocumentChunk> chunks)
    {
        lock (_lock)
        {
            var removed = _chunks.RemoveAll(c => string.Equals(c.FileName, fileName, StringComparison.OrdinalIgnoreCase));
            _chunks.AddRange(chunks);
            return removed > 0;
        }
    }

    public List<DocumentSummary> ListDocuments()
    {
        return Snapshot()
            .GroupBy(c => (c.DocumentId, c.FileName))
            .Select(g => new DocumentSummary(g.Key.DocumentId, g.Key.FileName, g.Count()))
            .ToList();
    }

    public List<(DocumentChunk Chunk, float Score)> Search(ReadOnlyMemory<float> query, int topK)
    {
        return Snapshot()
            .Select(chunk => (Chunk: chunk, Score: CosineSimilarity(query.Span, chunk.Vector.Span)))
            .OrderByDescending(r => r.Score)
            .Take(topK)
            .ToList();
    }

    private DocumentChunk[] Snapshot()
    {
        lock (_lock)
        {
            return [.. _chunks];
        }
    }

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

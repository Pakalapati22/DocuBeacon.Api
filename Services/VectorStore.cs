using DocuBeacon.Api.Models;

namespace DocuBeacon.Api.Services;

/// <summary>
/// In-memory vector store. Later this moves to a real vector database.
/// </summary>
public class VectorStore
{
    private readonly List<DocumentChunk> _chunks = [];

    public int Count => _chunks.Count;

    public void Add(DocumentChunk chunk) => _chunks.Add(chunk);

    public List<(DocumentChunk Chunk, float Score)> Search(ReadOnlyMemory<float> query, int topK)
    {
        return _chunks
            .Select(chunk => (Chunk: chunk, Score: CosineSimilarity(query.Span, chunk.Vector.Span)))
            .OrderByDescending(r => r.Score)
            .Take(topK)
            .ToList();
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

        return dot / (MathF.Sqrt(normA) * MathF.Sqrt(normB));
    }
}

using System.ComponentModel.DataAnnotations;

namespace DocuBeacon.Api.Options;

/// <summary>Chunking and retrieval settings.</summary>
public class RagOptions
{
    public const string SectionName = "Rag";

    [Range(1, 2000)]
    public required int ChunkSizeWords { get; init; }

    [Range(1, 50)]
    public required int TopK { get; init; }

    [Range(1, 512)]
    public required int EmbeddingBatchSize { get; init; }

    [Range(1, 100_000)]
    public required int MaxQuestionLength { get; init; }
}

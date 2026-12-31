using System.ComponentModel.DataAnnotations;

namespace DocuBeacon.Api.Options;

/// <summary>Chunking and retrieval settings.</summary>
public class RagOptions : IValidatableObject
{
    public const string SectionName = "Rag";

    [Range(1, 2000)]
    public required int ChunkSizeWords { get; init; }

    /// <summary>Words repeated from the end of one chunk at the start of the next.</summary>
    [Range(0, 1999)]
    public required int ChunkOverlapWords { get; init; }

    [Range(1, 50)]
    public required int TopK { get; init; }

    [Range(1, 512)]
    public required int EmbeddingBatchSize { get; init; }

    [Range(1, 100_000)]
    public required int MaxQuestionLength { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (ChunkOverlapWords >= ChunkSizeWords)
        {
            yield return new ValidationResult(
                $"{nameof(ChunkOverlapWords)} must be smaller than {nameof(ChunkSizeWords)}.", [nameof(ChunkOverlapWords)]);
        }
    }
}

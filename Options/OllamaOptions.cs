using System.ComponentModel.DataAnnotations;

namespace DocuBeacon.Api.Options;

/// <summary>Where Ollama runs and which local models to use.</summary>
public class OllamaOptions
{
    public const string SectionName = "Ollama";

    [Required]
    public required Uri Endpoint { get; init; }

    [Required]
    public required string ChatModel { get; init; }

    [Required]
    public required string EmbeddingModel { get; init; }

    [Range(1, 3600)]
    public required int TimeoutSeconds { get; init; }
}

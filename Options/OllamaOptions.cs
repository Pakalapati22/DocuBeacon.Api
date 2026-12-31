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

    /// <summary>Label the embedding model expects before stored text. Empty for models that use none.</summary>
    public string DocumentPrefix { get; init; } = "";

    /// <summary>Label the embedding model expects before a question. Empty for models that use none.</summary>
    public string QueryPrefix { get; init; } = "";

    [Range(1, 3600)]
    public required int TimeoutSeconds { get; init; }
}

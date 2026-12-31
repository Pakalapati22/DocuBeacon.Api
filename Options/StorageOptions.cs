using System.ComponentModel.DataAnnotations;

namespace DocuBeacon.Api.Options;

/// <summary>Where documents are stored.</summary>
public class StorageOptions
{
    public const string SectionName = "Storage";

    /// <summary>The SQLite file. A relative path starts at the app's folder.</summary>
    [Required]
    public required string DatabasePath { get; init; }
}

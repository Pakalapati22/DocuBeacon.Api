using System.ComponentModel.DataAnnotations;

namespace DocuBeacon.Api.Options;

/// <summary>Limits for PDF uploads.</summary>
public class UploadOptions
{
    public const string SectionName = "Upload";

    [Range(1, 500)]
    public required int MaxFileSizeMb { get; init; }

    [Range(1, 100)]
    public required int MaxFilesPerRequest { get; init; }

    public long MaxFileSizeBytes => MaxFileSizeMb * 1024L * 1024L;

    /// <summary>Whole-request limit: every file at its maximum size, plus 1 MB for the multipart headers.</summary>
    public long MaxRequestSizeBytes => MaxFileSizeBytes * MaxFilesPerRequest + 1024L * 1024L;
}

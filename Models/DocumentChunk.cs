namespace DocuBeacon.Api.Models;

/// <summary>
/// A piece of a document with its embedding. FileName and Page are set for PDF
/// chunks so answers can cite "filename, page X"; raw text has neither.
/// </summary>
public record DocumentChunk(
    string Text,
    ReadOnlyMemory<float> Vector,
    Guid DocumentId = default,
    string? FileName = null,
    int? Page = null);

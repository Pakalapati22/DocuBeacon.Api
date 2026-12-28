using System.Text.Json.Serialization;

namespace DocuBeacon.Api.Models;

public record EmbeddingPreview(int Dimensions, float[] FirstValues);

public record IngestResponse(int ChunksStored, int TotalChunks);

/// <summary>
/// A retrieved chunk. FileName and Page are left out of the JSON for raw text
/// chunks, which keeps their original { score, text } shape.
/// </summary>
public record SourceResponse(
    float Score,
    string Text,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? FileName,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Page);

public record AskResponse(string Answer, IReadOnlyList<SourceResponse> Sources);

public record PdfFileResponse(string FileName, int Pages, int ChunksStored, bool Replaced);

public record PdfIngestResponse(IReadOnlyList<PdfFileResponse> Files, int TotalChunks);

/// <summary>A stored document. FileName is null for raw text sent to POST /documents.</summary>
public record DocumentSummary(Guid Id, string? FileName, int Chunks);

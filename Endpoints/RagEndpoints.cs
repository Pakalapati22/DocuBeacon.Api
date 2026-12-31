using DocuBeacon.Api.Models;
using DocuBeacon.Api.Options;
using DocuBeacon.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace DocuBeacon.Api.Endpoints;

public static class RagEndpoints
{
    public static void MapRagEndpoints(this WebApplication app)
    {
        var upload = app.Services.GetRequiredService<IOptions<UploadOptions>>().Value;

        app.MapGet("/chat", (string q, RagService rag, CancellationToken ct) => rag.ChatAsync(q, ct));

        app.MapGet("/embed", (string text, RagService rag, CancellationToken ct) => rag.EmbedAsync(text, ct));

        app.MapGet("/documents", (RagService rag) => rag.ListDocuments());

        app.MapPost("/documents", (DocumentRequest request, RagService rag, CancellationToken ct) =>
            rag.IngestTextAsync(request.Text, ct));

        app.MapDelete("/documents/{id:guid}", (Guid id, RagService rag) =>
        {
            rag.RemoveDocument(id);
            return TypedResults.NoContent();
        });

        // Antiforgery is off because the API has no cookies or sign-in for a forged request to abuse.
        app.MapPost("/documents/pdf", (IFormFileCollection files, RagService rag, CancellationToken ct) =>
                rag.IngestPdfsAsync(files, ct))
            .DisableAntiforgery()
            .WithMetadata(new RequestSizeLimitAttribute(upload.MaxRequestSizeBytes))
            .WithFormOptions(multipartBodyLengthLimit: upload.MaxRequestSizeBytes);

        app.MapGet("/search", (string q, RagService rag, CancellationToken ct) => rag.SearchAsync(q, ct));

        app.MapGet("/ask", (string q, RagService rag, CancellationToken ct) => rag.AskAsync(q, ct));
    }
}

using DocuBeacon.Api.Models;
using DocuBeacon.Api.Options;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace DocuBeacon.Api.Services;

/// <summary>The RAG pipeline: ingest documents, retrieve chunks, and answer questions from them.</summary>
public class RagService(
    IChatClient chat,
    IEmbeddingGenerator<string, Embedding<float>> embedder,
    VectorStore store,
    PdfTextExtractor pdfExtractor,
    PdfUploadValidator uploadValidator,
    IOptions<RagOptions> options,
    IOptions<OllamaOptions> ollamaOptions)
{
    private const int EmbeddingPreviewLength = 5;

    private readonly RagOptions _options = options.Value;
    private readonly OllamaOptions _ollama = ollamaOptions.Value;

    public async Task<string> ChatAsync(string message, CancellationToken cancellationToken)
    {
        RequireQuestion(message);
        var response = await chat.GetResponseAsync(message, cancellationToken: cancellationToken);
        return response.Text;
    }

    public async Task<EmbeddingPreview> EmbedAsync(string text, CancellationToken cancellationToken)
    {
        RequireText(text, "text");
        var embedding = await embedder.GenerateAsync(text, cancellationToken: cancellationToken);
        var preview = embedding.Vector[..Math.Min(EmbeddingPreviewLength, embedding.Vector.Length)];
        return new EmbeddingPreview(embedding.Vector.Length, preview.ToArray());
    }

    /// <summary>Splits raw text into chunks, embeds each chunk, and stores the vectors.</summary>
    public async Task<IngestResponse> IngestTextAsync(string? text, CancellationToken cancellationToken)
    {
        RequireText(text, "text");
        var pieces = Split(text!, page: null).ToList();
        var chunks = await EmbedChunksAsync(pieces, fileName: null, cancellationToken);

        store.AddRange(chunks);
        return new IngestResponse(chunks.Count, store.Count);
    }

    /// <summary>
    /// Ingests PDFs as one unit: nothing is stored unless every file is valid and embedded.
    /// A file with the same name as an earlier upload replaces it.
    /// </summary>
    public async Task<PdfIngestResponse> IngestPdfsAsync(IReadOnlyList<IFormFile> files, CancellationToken cancellationToken)
    {
        await uploadValidator.ValidateAsync(files, cancellationToken);

        // Read every file before embedding, so that a bad file fails fast.
        var parsed = files.Select(file => ParsePdf(file, cancellationToken)).ToList();

        var embedded = new List<(ParsedPdf Pdf, List<DocumentChunk> Chunks)>();
        foreach (var pdf in parsed)
        {
            embedded.Add((pdf, await EmbedChunksAsync(pdf.Pieces, pdf.FileName, cancellationToken)));
        }

        var replaced = store.ReplaceFiles(
            embedded.Select(e => (e.Pdf.FileName, (IReadOnlyCollection<DocumentChunk>)e.Chunks)));
        var results = embedded
            .Zip(replaced, (e, wasReplaced) => new PdfFileResponse(
                e.Pdf.FileName, e.Pdf.PageCount, e.Chunks.Count, wasReplaced))
            .ToList();
        return new PdfIngestResponse(results, store.Count);
    }

    public IReadOnlyList<DocumentSummary> ListDocuments() => store.ListDocuments();

    public void RemoveDocument(Guid id)
    {
        if (!store.RemoveDocument(id))
        {
            throw new RequestRejectedException(StatusCodes.Status404NotFound, "There is no document with this id.");
        }
    }

    /// <summary>Embeds the question and finds the closest chunks by cosine similarity.</summary>
    public async Task<IReadOnlyList<SourceResponse>> SearchAsync(string question, CancellationToken cancellationToken)
    {
        RequireQuestion(question);
        var queryEmbedding = await embedder.GenerateAsync(_ollama.QueryPrefix + question, cancellationToken: cancellationToken);
        return store.Search(queryEmbedding.Vector, _options.TopK)
            .Select(r => new SourceResponse(r.Score, r.Chunk.Text, r.Chunk.FileName, r.Chunk.Page))
            .ToList();
    }

    /// <summary>
    /// Retrieves the closest chunks, asks the model to answer using only those
    /// chunks, and returns the answer with its sources. [n] in the answer is sources[n - 1].
    /// </summary>
    public async Task<AskResponse> AskAsync(string question, CancellationToken cancellationToken)
    {
        var sources = await SearchAsync(question, cancellationToken);
        var response = await chat.GetResponseAsync(BuildPrompt(question, sources), cancellationToken: cancellationToken);
        return new AskResponse(response.Text, sources);
    }

    private static string BuildPrompt(string question, IReadOnlyList<SourceResponse> sources)
    {
        var context = string.Join("\n\n", sources.Select((s, i) => $"[{i + 1}] {s.Text}"));
        return $"""
            You answer questions using only the sources provided.
            Write a complete sentence that answers the question, and end it with the source number in brackets, like this example: "Naresh works at GEICO [1]."
            If the sources do not contain the answer, reply: I don't know based on the provided sources.

            Sources:
            {context}

            Question: {question}
            Answer:
            """;
    }

    private ParsedPdf ParsePdf(IFormFile file, CancellationToken cancellationToken)
    {
        var fileName = PdfUploadValidator.GetSafeFileName(file);
        using var stream = file.OpenReadStream();
        var content = pdfExtractor.Extract(stream, fileName, cancellationToken);

        // Chunk each page separately so that every chunk belongs to exactly one page.
        var pieces = content.Pages
            .SelectMany(page => Split(page.Text, page.Number))
            .ToList();
        if (pieces.Count == 0)
        {
            throw new RequestRejectedException(StatusCodes.Status422UnprocessableEntity,
                $"\"{fileName}\" has no readable text. It may be a scan, which needs OCR first.");
        }

        return new ParsedPdf(fileName, content.PageCount, pieces);
    }

    private IEnumerable<ChunkText> Split(string text, int? page) =>
        Chunker.Split(text, _options.ChunkSizeWords, _options.ChunkOverlapWords).Select(t => new ChunkText(t, page));

    private async Task<List<DocumentChunk>> EmbedChunksAsync(
        IReadOnlyList<ChunkText> pieces, string? fileName, CancellationToken cancellationToken)
    {
        var documentId = Guid.NewGuid();
        var chunks = new List<DocumentChunk>(pieces.Count);

        foreach (var batch in pieces.Chunk(_options.EmbeddingBatchSize))
        {
            // The label only guides the embedding. It is not part of the stored text.
            var embeddings = await embedder.GenerateAsync(
                batch.Select(p => _ollama.DocumentPrefix + p.Text), cancellationToken: cancellationToken);
            chunks.AddRange(batch.Zip(embeddings, (piece, embedding) =>
                new DocumentChunk(piece.Text, embedding.Vector, documentId, fileName, piece.Page)));
        }

        return chunks;
    }

    private void RequireQuestion(string question)
    {
        RequireText(question, "q");
        if (question.Length > _options.MaxQuestionLength)
        {
            throw new RequestRejectedException(StatusCodes.Status400BadRequest,
                $"The question is longer than {_options.MaxQuestionLength} characters.");
        }
    }

    private static void RequireText(string? value, string name)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new RequestRejectedException(StatusCodes.Status400BadRequest, $"\"{name}\" must not be empty.");
        }
    }

    private record ChunkText(string Text, int? Page);

    private record ParsedPdf(string FileName, int PageCount, IReadOnlyList<ChunkText> Pieces);
}

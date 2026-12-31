using DocuBeacon.Api.Models;
using DocuBeacon.Api.Services;
using DocuBeacon.Tests.Fixtures;

namespace DocuBeacon.Tests.Services;

public sealed class VectorStoreTests : IDisposable
{
    private readonly TempDatabase _database = new();
    private readonly VectorStore _store;

    public VectorStoreTests() => _store = new VectorStore(_database.FilePath, "model-a");

    public void Dispose() => _database.Dispose();

    [Fact]
    public void Search_ranks_chunks_by_cosine_similarity()
    {
        _store.Add(new DocumentChunk("opposite", new float[] { -1, 0 }));
        _store.Add(new DocumentChunk("diagonal", new float[] { 1, 1 }));
        _store.Add(new DocumentChunk("same", new float[] { 1, 0 }));
        _store.Add(new DocumentChunk("unrelated", new float[] { 0, 1 }));

        var results = _store.Search(new float[] { 1, 0 }, topK: 4);

        Assert.Equal(["same", "diagonal", "unrelated", "opposite"], results.Select(r => r.Chunk.Text));
        Assert.Equal([1f, 0.7071f, 0f, -1f], results.Select(r => MathF.Round(r.Score, 4)));
    }

    [Fact]
    public void Search_compares_direction_and_ignores_vector_length()
    {
        _store.Add(new DocumentChunk("long but off", new float[] { 100, 100 }));
        _store.Add(new DocumentChunk("short but aligned", new float[] { 0.1f, 0 }));

        Assert.Equal("short but aligned", _store.Search(new float[] { 5, 0 }, topK: 1).Single().Chunk.Text);
    }

    [Fact]
    public void Search_returns_at_most_topK_results()
    {
        for (var i = 0; i < 5; i++)
        {
            _store.Add(new DocumentChunk($"chunk {i}", new float[] { 1, i }));
        }

        Assert.Equal(["chunk 0", "chunk 1"], _store.Search(new float[] { 1, 0 }, topK: 2).Select(r => r.Chunk.Text));
    }

    [Fact]
    public void Search_on_an_empty_store_returns_nothing()
    {
        Assert.Empty(_store.Search(new float[] { 1, 0 }, topK: 3));
    }

    [Fact]
    public void A_zero_vector_scores_zero_instead_of_NaN()
    {
        _store.Add(new DocumentChunk("zero", new float[] { 0, 0 }));

        Assert.Equal(0f, _store.Search(new float[] { 1, 0 }, topK: 1).Single().Score);
    }

    [Fact]
    public void ReplaceFiles_swaps_only_the_chunks_of_that_file()
    {
        DocumentChunk Chunk(string text, string file) => new(text, new float[] { 1, 0 }, Guid.NewGuid(), file, Page: 1);
        _store.Add(new DocumentChunk("raw", new float[] { 1, 0 }));

        Assert.Equal([false, false],
            _store.ReplaceFiles([("é.pdf", [Chunk("old", "é.pdf")]), ("b.pdf", [Chunk("other", "b.pdf")])]));
        Assert.Equal([true], _store.ReplaceFiles([("É.pdf", [Chunk("new", "É.pdf")])]));

        Assert.Equal(["raw", "other", "new"], _store.Search(new float[] { 1, 0 }, topK: 10).Select(r => r.Chunk.Text));
    }

    [Fact]
    public void RemoveDocument_erases_only_that_document()
    {
        var id = Guid.NewGuid();
        _store.Add(new DocumentChunk("confidential one", new float[] { 1, 0 }, id, "a.pdf", Page: 1));
        _store.Add(new DocumentChunk("confidential two", new float[] { 1, 0 }, id, "a.pdf", Page: 2));
        _store.Add(new DocumentChunk("other", new float[] { 1, 0 }, Guid.NewGuid(), "b.pdf", Page: 1));

        Assert.True(_store.RemoveDocument(id));
        Assert.False(_store.RemoveDocument(id));

        Assert.Equal("other", _store.Search(new float[] { 1, 0 }, topK: 10).Single().Chunk.Text);
        Assert.DoesNotContain("confidential", File.ReadAllText(_database.FilePath, System.Text.Encoding.Latin1));
    }

    [Fact]
    public void ReplaceFiles_stores_nothing_when_one_file_fails()
    {
        DocumentChunk Chunk(string text) => new(text, new float[] { 1, 0 }, Guid.NewGuid(), "a.pdf", Page: 1);
        _store.ReplaceFiles([("a.pdf", [Chunk("old")])]);

        Assert.ThrowsAny<Exception>(() => _store.ReplaceFiles([("a.pdf", [Chunk("new")]), ("b.pdf", [Chunk(null!)])]));

        Assert.Equal("old", _store.Search(new float[] { 1, 0 }, topK: 10).Single().Chunk.Text);
    }

    [Fact]
    public void Chunks_are_unchanged_after_the_file_is_reopened()
    {
        var pdf = new DocumentChunk("naïve text", new float[] { 0.1f, -2.5f }, Guid.NewGuid(), "a.pdf", Page: 3);
        _store.Add(pdf);
        _store.Add(new DocumentChunk("raw", new float[] { -1, 0 }));

        var reopened = new VectorStore(_database.FilePath, "model-a");

        Assert.Equal(2, reopened.Count);
        Assert.Equal([new DocumentSummary(pdf.DocumentId, "a.pdf", 1), new DocumentSummary(Guid.Empty, null, 1)],
            reopened.ListDocuments());
        var found = reopened.Search(new float[] { 0.1f, -2.5f }, topK: 1).Single().Chunk;
        Assert.Equal(pdf with { Vector = found.Vector }, found);
        Assert.Equal(pdf.Vector.ToArray(), found.Vector.ToArray());
    }

    [Fact]
    public void Refuses_documents_that_were_embedded_with_another_model()
    {
        _ = new VectorStore(_database.FilePath, "model-b"); // Nothing is stored yet, so any model is fine.
        _store.Add(new DocumentChunk("text", new float[] { 1, 0 }));

        var error = Assert.Throws<InvalidOperationException>(() => new VectorStore(_database.FilePath, "model-b"));

        Assert.Contains("model-a", error.Message);
    }

    [Fact]
    public async Task Handles_reads_and_writes_at_the_same_time()
    {
        await Task.WhenAll(Enumerable.Range(0, 40).Select(i => Task.Run(() =>
        {
            _store.Add(new DocumentChunk($"chunk {i}", new float[] { 1, i }));
            _store.Search(new float[] { 1, 0 }, topK: 3);
        })));

        Assert.Equal(40, _store.Count);
    }
}

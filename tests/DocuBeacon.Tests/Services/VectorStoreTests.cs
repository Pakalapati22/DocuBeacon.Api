using DocuBeacon.Api.Models;
using DocuBeacon.Api.Services;

namespace DocuBeacon.Tests.Services;

public class VectorStoreTests
{
    private readonly VectorStore _store = new();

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
    public void ReplaceFile_swaps_only_the_chunks_of_that_file()
    {
        DocumentChunk Chunk(string text, string file) => new(text, new float[] { 1, 0 }, Guid.NewGuid(), file, Page: 1);
        _store.Add(new DocumentChunk("raw", new float[] { 1, 0 }));

        Assert.False(_store.ReplaceFile("a.pdf", [Chunk("old", "a.pdf")]));
        Assert.False(_store.ReplaceFile("b.pdf", [Chunk("other", "b.pdf")]));
        Assert.True(_store.ReplaceFile("A.pdf", [Chunk("new", "A.pdf")]));

        Assert.Equal(["raw", "other", "new"], _store.Search(new float[] { 1, 0 }, topK: 10).Select(r => r.Chunk.Text));
    }
}

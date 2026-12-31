using DocuBeacon.Api.Services;

namespace DocuBeacon.Tests.Services;

public class ChunkerTests
{
    [Fact]
    public void Splits_at_the_word_limit_and_keeps_the_remainder()
    {
        Assert.Equal(["one two", "three four", "five"], Chunker.Split("one two three four five", maxWords: 2));
    }

    [Fact]
    public void Each_chunk_repeats_the_end_of_the_one_before()
    {
        Assert.Equal(["a b c d", "c d e f", "e f g"], Chunker.Split("a b c d e f g", maxWords: 4, overlapWords: 2));
    }

    [Theory]
    [InlineData("a", 1)]
    [InlineData("a b c d", 1)]
    [InlineData("a b c d e", 2)]
    [InlineData("a b c d e f", 2)]
    public void Overlap_never_adds_a_chunk_without_new_words(string text, int expectedChunks)
    {
        Assert.Equal(expectedChunks, Chunker.Split(text, maxWords: 4, overlapWords: 2).Count);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(4)]
    public void Rejects_an_overlap_that_is_negative_or_as_long_as_a_chunk(int overlapWords)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Chunker.Split("one two", maxWords: 4, overlapWords));
    }

    [Fact]
    public void Text_at_exactly_the_limit_is_one_chunk()
    {
        Assert.Equal(["one two three"], Chunker.Split("one two three", maxWords: 3));
    }

    [Fact]
    public void Repeated_spaces_do_not_count_as_words()
    {
        Assert.Equal(["one two", "three"], Chunker.Split("  one   two  three ", maxWords: 2));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Blank_text_has_no_chunks(string text)
    {
        Assert.Empty(Chunker.Split(text, maxWords: 5));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Rejects_a_limit_below_one(int maxWords)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Chunker.Split("one two", maxWords));
    }
}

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

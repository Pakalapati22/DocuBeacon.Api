namespace DocuBeacon.Api.Services;

public static class Chunker
{
    /// <summary>
    /// Splits text into chunks of at most maxWords. Each chunk starts with the last overlapWords
    /// of the one before, so a sentence cut at one chunk's end can still be whole in the next.
    /// </summary>
    public static List<string> Split(string text, int maxWords, int overlapWords = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxWords);
        ArgumentOutOfRangeException.ThrowIfNegative(overlapWords);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(overlapWords, maxWords);

        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var chunks = new List<string>();

        // Stop once every word is covered, or the last chunk would only repeat the end of the one before.
        for (var i = 0; i == 0 ? words.Length > 0 : i + overlapWords < words.Length; i += maxWords - overlapWords)
        {
            chunks.Add(string.Join(' ', words.Skip(i).Take(maxWords)));
        }

        return chunks;
    }
}

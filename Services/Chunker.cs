namespace DocuBeacon.Api.Services;

public static class Chunker
{
    public static List<string> Split(string text, int maxWords)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxWords);

        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var chunks = new List<string>();

        for (var i = 0; i < words.Length; i += maxWords)
        {
            chunks.Add(string.Join(' ', words.Skip(i).Take(maxWords)));
        }

        return chunks;
    }
}

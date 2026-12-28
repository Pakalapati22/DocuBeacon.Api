namespace DocuBeacon.Api.Models;

public record DocumentChunk(string Text, ReadOnlyMemory<float> Vector);

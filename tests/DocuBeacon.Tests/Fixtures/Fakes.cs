using Microsoft.Extensions.AI;

namespace DocuBeacon.Tests.Fixtures;

/// <summary>Stands in for the chat model: returns a fixed reply and records the prompts it receives.</summary>
public sealed class FakeChatClient : IChatClient
{
    public string Reply { get; set; } = "Fake answer [1].";

    public Exception? Error { get; set; }

    public List<string> Prompts { get; } = [];

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        Prompts.Add(string.Join('\n', messages.Select(m => m.Text)));
        return Error is null
            ? Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, Reply)))
            : Task.FromException<ChatResponse>(Error);
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose()
    {
    }
}

/// <summary>
/// Stands in for the embedding model. Each dimension counts one topic word,
/// so texts about the same topic get similar vectors.
/// Records the texts it receives.
/// </summary>
public sealed class FakeEmbeddingGenerator : IEmbeddingGenerator<string, Embedding<float>>
{
    private static readonly string[] Topics = ["vacation", "salary", "office", "laptop", "training", "travel"];

    public Exception? Error { get; set; }

    public List<string> Inputs { get; } = [];

    public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
    {
        var texts = values.ToList();
        Inputs.AddRange(texts);
        return Error is null
            ? Task.FromResult(new GeneratedEmbeddings<Embedding<float>>(texts.Select(v => new Embedding<float>(Embed(v)))))
            : Task.FromException<GeneratedEmbeddings<Embedding<float>>>(Error);
    }

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose()
    {
    }

    private static float[] Embed(string text) =>
        [.. Topics.Select(topic => (float)(text.Split(topic, StringSplitOptions.None).Length - 1))];
}

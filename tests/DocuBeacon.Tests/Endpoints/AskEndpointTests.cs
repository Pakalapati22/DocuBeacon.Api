using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DocuBeacon.Tests.Fixtures;

namespace DocuBeacon.Tests.Endpoints;

public sealed class AskEndpointTests : IDisposable
{
    private readonly DocuBeaconFactory _factory = new();
    private readonly HttpClient _client;

    public AskEndpointTests() => _client = _factory.CreateClient();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Answers_from_the_best_matching_chunks()
    {
        await AddText("The vacation policy gives 25 days.");
        await AddText("The office opens at eight.");
        _factory.Chat.Reply = "You get 25 days [1].";

        var result = await _client.GetFromJsonAsync<JsonElement>("/ask?q=How much vacation do I get?");

        Assert.Equal("You get 25 days [1].", result.GetProperty("answer").GetString());
        var sources = result.GetProperty("sources").EnumerateArray().ToList();
        Assert.Equal(["The vacation policy gives 25 days.", "The office opens at eight."],
            sources.Select(s => s.GetProperty("text").GetString()));
        Assert.Equal([1f, 0f], sources.Select(s => s.GetProperty("score").GetSingle()));
    }

    [Fact]
    public async Task Sends_the_question_and_numbered_sources_to_the_model()
    {
        await AddText("The vacation policy gives 25 days.");

        await _client.GetAsync("/ask?q=How much vacation do I get?");

        var prompt = Assert.Single(_factory.Chat.Prompts);
        Assert.Contains("[1] The vacation policy gives 25 days.", prompt);
        Assert.Contains("Question: How much vacation do I get?", prompt);
    }

    [Fact]
    public async Task Labels_stored_text_and_questions_for_the_embedding_model()
    {
        await AddText("The vacation policy gives 25 days.");

        var results = await _client.GetFromJsonAsync<JsonElement>("/search?q=vacation");

        Assert.Equal(["search_document: The vacation policy gives 25 days.", "search_query: vacation"], _factory.Embedder.Inputs);
        Assert.Equal("The vacation policy gives 25 days.", results[0].GetProperty("text").GetString());
    }

    [Fact]
    public async Task Raw_text_sources_keep_the_original_response_shape()
    {
        await AddText("The vacation policy gives 25 days.");

        var result = await _client.GetFromJsonAsync<JsonElement>("/ask?q=vacation");

        Assert.Equal(["answer", "sources"], result.EnumerateObject().Select(p => p.Name));
        Assert.Equal(["score", "text"], result.GetProperty("sources")[0].EnumerateObject().Select(p => p.Name));
    }

    [Fact]
    public async Task Pdf_sources_include_the_file_name_and_page()
    {
        var pdf = TestPdf.Create("The office opens at eight.", "The vacation policy gives 25 days.");
        await _client.PostAsync("/documents/pdf", DocuBeaconFactory.PdfForm(("handbook.pdf", pdf)));

        var result = await _client.GetFromJsonAsync<JsonElement>("/ask?q=vacation");

        var best = result.GetProperty("sources")[0];
        Assert.Equal("handbook.pdf", best.GetProperty("fileName").GetString());
        Assert.Equal(2, best.GetProperty("page").GetInt32());
        Assert.Equal("The vacation policy gives 25 days.", best.GetProperty("text").GetString());
    }

    [Fact]
    public async Task Rejects_missing_blank_and_overlong_questions()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync("/ask")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync("/ask?q=%20")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync($"/ask?q={new string('a', 201)}")).StatusCode);
        Assert.Empty(_factory.Chat.Prompts);
    }

    [Fact]
    public async Task Returns_503_with_a_hint_when_Ollama_is_not_running()
    {
        _factory.Embedder.Error = new HttpRequestException("Connection refused");

        var response = await _client.GetAsync("/ask?q=vacation");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains("ollama serve", problem.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Returns_504_when_the_model_times_out()
    {
        _factory.Chat.Error = new TaskCanceledException("Timed out", new TimeoutException());

        Assert.Equal(HttpStatusCode.GatewayTimeout, (await _client.GetAsync("/ask?q=vacation")).StatusCode);
    }

    private async Task AddText(string text) =>
        (await _client.PostAsJsonAsync("/documents", new { text })).EnsureSuccessStatusCode();
}

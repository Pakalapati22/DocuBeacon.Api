using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DocuBeacon.Tests.Fixtures;

namespace DocuBeacon.Tests.Endpoints;

public sealed class DocumentEndpointTests : IDisposable
{
    private readonly DocuBeaconFactory _factory = new();
    private readonly HttpClient _client;

    public DocumentEndpointTests() => _client = _factory.CreateClient();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Uploads_several_pdfs_and_lists_them_with_chunk_counts()
    {
        var response = await Upload(
            ("a.pdf", TestPdf.Create("one two three four five six seven eight nine", "ten")),
            ("b.pdf", TestPdf.Create("single chunk")));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(4, result.GetProperty("totalChunks").GetInt32());
        Assert.Equal([("a.pdf", 3), ("b.pdf", 1)], await ListDocuments());
    }

    [Fact]
    public async Task Uploading_the_same_file_name_replaces_the_earlier_version()
    {
        await Upload(("a.pdf", TestPdf.Create("first", "version")));
        await Upload(("a.pdf", TestPdf.Create("second")));

        Assert.Equal([("a.pdf", 1)], await ListDocuments());
    }

    [Fact]
    public async Task Removes_one_document_and_returns_404_when_it_is_gone()
    {
        await Upload(("a.pdf", TestPdf.Create("one")), ("b.pdf", TestPdf.Create("two")));
        var documents = await _client.GetFromJsonAsync<JsonElement>("/documents");
        var url = $"/documents/{documents[0].GetProperty("id").GetString()}";

        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync(url)).StatusCode);

        Assert.Equal([("b.pdf", 1)], await ListDocuments());
        Assert.Equal(HttpStatusCode.NotFound, (await _client.DeleteAsync(url)).StatusCode);
    }

    [Fact]
    public async Task Documents_are_still_there_after_a_restart()
    {
        using var database = new TempDatabase();
        using (var firstRun = new DocuBeaconFactory(database.FilePath))
        {
            await firstRun.CreateClient().PostAsync("/documents/pdf",
                DocuBeaconFactory.PdfForm(("handbook.pdf", TestPdf.Create("The vacation policy gives 25 days."))));
        }

        using var secondRun = new DocuBeaconFactory(database.FilePath);
        var results = await secondRun.CreateClient().GetFromJsonAsync<JsonElement>("/search?q=vacation");

        Assert.Equal("handbook.pdf", results[0].GetProperty("fileName").GetString());
    }

    [Fact]
    public async Task Rejects_a_file_that_is_not_a_pdf_even_when_renamed()
    {
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await Upload(("notes.txt", TestPdf.Create("x")))).StatusCode);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await Upload(("fake.pdf", "plain text"u8.ToArray()))).StatusCode);
    }

    [Fact]
    public async Task Rejects_a_file_over_the_size_limit()
    {
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge,
            (await Upload(("big.pdf", new byte[1024 * 1024 + 1]))).StatusCode);
    }

    [Fact]
    public async Task Rejects_a_pdf_without_text()
    {
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Upload(("scan.pdf", TestPdf.Create("")))).StatusCode);
    }

    [Fact]
    public async Task Rejects_empty_uploads_and_too_many_files()
    {
        var pdf = TestPdf.Create("x");
        var noFiles = new MultipartFormDataContent { { new StringContent("value"), "field" } };

        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsync("/documents/pdf", noFiles)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(("empty.pdf", []))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(("a.pdf", pdf), ("b.pdf", pdf), ("c.pdf", pdf))).StatusCode);
    }

    [Fact]
    public async Task One_bad_file_means_nothing_is_stored()
    {
        await Upload(("good.pdf", TestPdf.Create("fine")), ("bad.pdf", "plain text"u8.ToArray()));

        Assert.Empty(await ListDocuments());
    }

    [Fact]
    public async Task Existing_endpoints_keep_their_response_shapes()
    {
        var added = await _client.PostAsJsonAsync("/documents", new { text = "The office opens at eight." });
        Assert.Equal("""{"chunksStored":1,"totalChunks":1}""", await added.Content.ReadAsStringAsync());

        Assert.Equal("""[{"score":1,"text":"The office opens at eight."}]""", await _client.GetStringAsync("/search?q=office"));
        Assert.Equal("""{"dimensions":6,"firstValues":[0,0,1,0,0]}""", await _client.GetStringAsync("/embed?text=office"));
        Assert.Equal("Fake answer [1].", await _client.GetStringAsync("/chat?q=hello"));
    }

    [Fact]
    public async Task Rejects_blank_text()
    {
        Assert.Equal(HttpStatusCode.BadRequest,
            (await _client.PostAsJsonAsync("/documents", new { text = " " })).StatusCode);
    }

    [Theory]
    [InlineData("/", "text/html")]
    [InlineData("/swagger/v1/swagger.json", "application/json")]
    public async Task Serves_the_ui_and_the_api_description(string path, string mediaType)
    {
        var response = await _client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(mediaType, response.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/app.js")]
    [InlineData("/styles.css")]
    public async Task Browsers_check_for_a_newer_version_of_the_ui(string path)
    {
        Assert.True((await _client.GetAsync(path)).Headers.CacheControl?.NoCache);
    }

    private Task<HttpResponseMessage> Upload(params (string Name, byte[] Bytes)[] files) =>
        _client.PostAsync("/documents/pdf", DocuBeaconFactory.PdfForm(files));

    private async Task<List<(string?, int)>> ListDocuments()
    {
        var documents = await _client.GetFromJsonAsync<JsonElement>("/documents");
        return [.. documents.EnumerateArray().Select(d => (d.GetProperty("fileName").GetString(), d.GetProperty("chunks").GetInt32()))];
    }
}

using System.Net.Http.Headers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace DocuBeacon.Tests.Fixtures;

/// <summary>Runs the real API in memory with both Ollama clients replaced by fakes.</summary>
public sealed class DocuBeaconFactory : WebApplicationFactory<Program>
{
    public FakeChatClient Chat { get; } = new();

    public FakeEmbeddingGenerator Embedder { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Small limits keep the limit tests fast.
        builder.UseSetting("Rag:ChunkSizeWords", "8");
        builder.UseSetting("Rag:MaxQuestionLength", "200");
        builder.UseSetting("Upload:MaxFileSizeMb", "1");
        builder.UseSetting("Upload:MaxFilesPerRequest", "2");

        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IChatClient>(Chat);
            services.AddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(Embedder);
        });
    }

    public static MultipartFormDataContent PdfForm(params (string Name, byte[] Bytes)[] files)
    {
        var form = new MultipartFormDataContent();
        foreach (var (name, bytes) in files)
        {
            var content = new ByteArrayContent(bytes);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            form.Add(content, "files", name);
        }

        return form;
    }
}

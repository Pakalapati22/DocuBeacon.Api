using DocuBeacon.Api.Endpoints;
using DocuBeacon.Api.Options;
using DocuBeacon.Api.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using OllamaSharp;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// Return errors as problem+json.
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();

// Settings come from appsettings.json. A missing or invalid value stops the app at startup.
builder.Services.AddOptions<StorageOptions>().BindConfiguration(StorageOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddOptions<OllamaOptions>().BindConfiguration(OllamaOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddOptions<RagOptions>().BindConfiguration(RagOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddOptions<UploadOptions>().BindConfiguration(UploadOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();

// Register the local Ollama chat model as an IChatClient.
builder.Services.AddSingleton<IChatClient>(services =>
{
    var ollama = services.GetRequiredService<IOptions<OllamaOptions>>().Value;
    return CreateOllamaClient(ollama, ollama.ChatModel);
});

// Register the local Ollama embedding model.
builder.Services.AddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(services =>
{
    var ollama = services.GetRequiredService<IOptions<OllamaOptions>>().Value;
    return CreateOllamaClient(ollama, ollama.EmbeddingModel);
});

// SQLite vector store: chunks with their embeddings, in one file.
builder.Services.AddSingleton(services =>
{
    var storage = services.GetRequiredService<IOptions<StorageOptions>>().Value;
    var ollama = services.GetRequiredService<IOptions<OllamaOptions>>().Value;
    var path = Path.Combine(builder.Environment.ContentRootPath, storage.DatabasePath);
    return new VectorStore(path, ollama.EmbeddingModel);
});

builder.Services.AddSingleton<PdfTextExtractor>();
builder.Services.AddSingleton<PdfUploadValidator>();
builder.Services.AddScoped<RagService>();

var app = builder.Build();

// Open the database now, so that a problem with it stops the app at startup and not at the first request.
app.Services.GetRequiredService<VectorStore>();

// Configure the HTTP request pipeline.
app.UseExceptionHandler();
app.UseStatusCodePages(); // Gives errors without a body, such as 404, a problem+json body.

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

// The web UI in wwwroot, served at "/".
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    // Without this, browsers may keep using an old app.js or styles.css after an update. They still cache
    // the files, but check for a newer version each time.
    OnPrepareResponse = context => context.Context.Response.Headers.CacheControl = "no-cache",
});

app.MapRagEndpoints();

app.Run();

static OllamaApiClient CreateOllamaClient(OllamaOptions options, string model)
{
    var http = new HttpClient
    {
        BaseAddress = options.Endpoint,
        Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds),
    };
    return new OllamaApiClient(http, model);
}

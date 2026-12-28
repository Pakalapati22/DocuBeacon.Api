using DocuBeacon.Api.Models;
using DocuBeacon.Api.Services;
using Microsoft.Extensions.AI;

namespace DocuBeacon.Api.Endpoints;

public static class RagEndpoints
{
    public static void MapRagEndpoints(this WebApplication app)
    {
        app.MapGet("/chat", async (string q, IChatClient chat) =>
        {
            var response = await chat.GetResponseAsync(q);
            return response.Text;
        });

        app.MapGet("/embed", async (string text, IEmbeddingGenerator<string, Embedding<float>> embedder) =>
        {
            var embedding = await embedder.GenerateAsync(text);
            return new
            {
                dimensions = embedding.Vector.Length,
                firstValues = embedding.Vector.Span[..5].ToArray()
            };
        });

        // Ingestion: split a document into chunks, embed each chunk, store the vectors.
        app.MapPost("/documents", async (
            DocumentRequest request,
            IEmbeddingGenerator<string, Embedding<float>> embedder,
            VectorStore store) =>
        {
            var chunks = Chunker.Split(request.Text, maxWords: 100);
            foreach (var chunk in chunks)
            {
                var embedding = await embedder.GenerateAsync(chunk);
                store.Add(new DocumentChunk(chunk, embedding.Vector));
            }

            return new { chunksStored = chunks.Count, totalChunks = store.Count };
        });

        // Query: embed the question, find the closest chunks by cosine similarity.
        app.MapGet("/search", async (
            string q,
            IEmbeddingGenerator<string, Embedding<float>> embedder,
            VectorStore store) =>
        {
            var queryEmbedding = await embedder.GenerateAsync(q);
            var results = store.Search(queryEmbedding.Vector, topK: 3);
            return results.Select(r => new { score = r.Score, text = r.Chunk.Text });
        });

        // RAG answer: retrieve the closest chunks, ask the model to answer
        // using only those chunks, and return the answer with its sources.
        app.MapGet("/ask", async (
            string q,
            IEmbeddingGenerator<string, Embedding<float>> embedder,
            VectorStore store,
            IChatClient chat) =>
        {
            var queryEmbedding = await embedder.GenerateAsync(q);
            var results = store.Search(queryEmbedding.Vector, topK: 3);

            var context = string.Join("\n\n", results.Select((r, i) => $"[{i + 1}] {r.Chunk.Text}"));
            var prompt = $"""
                You answer questions using only the sources provided.
                Write a complete sentence that answers the question, and end it with the source number in brackets, like this example: "Naresh works at GEICO [1]."
                If the sources do not contain the answer, reply: I don't know based on the provided sources.

                Sources:
                {context}

                Question: {q}
                Answer:
                """;

            var response = await chat.GetResponseAsync(prompt);
            return new
            {
                answer = response.Text,
                sources = results.Select(r => new { score = r.Score, text = r.Chunk.Text })
            };
        });
    }
}

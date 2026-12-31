# DocuBeacon

Ask questions about your PDFs and get answers that cite the file and page they came from. DocuBeacon is a .NET 10 minimal API with a small web UI. The models run locally in [Ollama](https://ollama.com), so there are no cloud services or API keys.

![A question about an uploaded PDF, answered with a highlighted citation and a list of sources](docs/answer-with-citation.png)

## Setup

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and [Ollama](https://ollama.com/download). Download the two models once:

```bash
ollama pull llama3.1
ollama pull nomic-embed-text
```

## Build, test and run

Run these in this folder, the one that contains `DocuBeacon.Api.csproj`:

```bash
dotnet build
dotnet test tests/DocuBeacon.Tests
dotnet run --launch-profile http
```

The tests use fake models, so they don't need Ollama. The app does: start Ollama first with the desktop app or `ollama serve`.

- Web UI: https://jubilant-eureka-449vvgwx75jc4rw-5190.app.github.dev
- Swagger: http://localhost:5190/swagger

## Demo walkthrough

1. Open http://localhost:5190 and drop a PDF on the page. You can use your own or the sample, [`samples/kansas-deer-hunting-guide.pdf`](samples/kansas-deer-hunting-guide.pdf). Each file shows its upload progress, then appears under Documents with its chunk count.
2. Ask a question that the PDF answers. For the sample, try "When is firearm season in Kansas?" or "Do I need hunter education?" The first answer can be slow while Ollama loads the model.
3. Click a highlighted number in the answer. The matching source opens and shows the file name, page, score and the text the model read.
4. Ask about something the PDF doesn't cover. The model is told to say that it doesn't know.
5. Click the × next to a document and confirm to remove it. New answers no longer use it.

Each new question is added below the last one, with its own sources:

![Two questions in one conversation, each with its own citations and sources](docs/follow-up-question.png)

The same from the command line:

```bash
curl -F "files=@samples/kansas-deer-hunting-guide.pdf" http://localhost:5190/documents/pdf
curl -G http://localhost:5190/ask --data-urlencode "q=When is firearm season in Kansas?"
```

The answer looks like this, with the chunk text left out here. The wording and scores can vary:

```json
{
  "answer": "Regular firearm season is about 12 days starting the Wednesday after Thanksgiving [2].",
  "sources": [
    { "score": 0.76, "text": "...", "fileName": "kansas-deer-hunting-guide.pdf", "page": 1 },
    { "score": 0.73, "text": "...", "fileName": "kansas-deer-hunting-guide.pdf", "page": 1 }
  ]
}
```

To upload several files at once, repeat `-F "files=@..."`.

## API

| Method | Path | Input | Returns |
| --- | --- | --- | --- |
| POST | `/documents/pdf` | Multipart form with one or more PDF files | `{ files: [{ fileName, pages, chunksStored, replaced }], totalChunks }` |
| POST | `/documents` | JSON `{ "text": "..." }` | `{ chunksStored, totalChunks }` |
| GET | `/documents` | | `[{ id, fileName, chunks }]` |
| DELETE | `/documents/{id}` | An `id` from `GET /documents` | Nothing (204) |
| GET | `/ask` | `q` | `{ answer, sources: [{ score, text }] }` |
| GET | `/search` | `q` | `[{ score, text }]` |
| GET | `/chat` | `q` | The model's reply as plain text, without using documents |
| GET | `/embed` | `text` | `{ dimensions, firstValues }` |

Sources that come from a PDF also have `fileName` and `page`. Sources from raw text keep only `score` and `text`.

A PDF upload succeeds or fails as a whole: if one file is rejected, none are stored. Uploading a file with the same name as an earlier one replaces it.

Errors are returned as [problem+json](https://www.rfc-editor.org/rfc/rfc9457), with a readable message in `detail` in most cases:

| Status | Meaning |
| --- | --- |
| 400 | Missing, blank or too long input, an empty file, or too many files |
| 404 | There is no document with that id |
| 413 | A file or the whole upload is too large |
| 415 | A file is not a PDF |
| 422 | The PDF is damaged, password protected, or has no text (a scan) |
| 502 | Ollama returned an error, usually because a model isn't installed |
| 503 | Ollama isn't running |
| 504 | Ollama took too long to answer |

## Architecture

```
Upload:    PDF → PdfTextExtractor → Chunker → embedding model → VectorStore
Question:  question → embedding model → VectorStore (closest chunks) → chat model → answer + sources
```

| Folder | Contents |
| --- | --- |
| `Endpoints/` | `RagEndpoints` maps the routes. `ApiExceptionHandler` turns failures into HTTP errors. |
| `Services/` | `RagService` runs the pipeline. `PdfTextExtractor` reads text per page with PdfPig, `PdfUploadValidator` checks files, `Chunker` splits text, and `VectorStore` keeps chunks in SQLite and ranks them by cosine similarity. |
| `Models/` | Request, response and chunk records |
| `Options/` | Typed settings, checked at startup |
| `samples/` | A sample PDF for the demo |
| `wwwroot/` | The web UI in plain HTML, CSS and JavaScript, with no build step |
| `tests/DocuBeacon.Tests/` | xUnit tests, in `Services/` and `Endpoints/` folders that match the API. `Fixtures/` has the fake models and test helpers. |

Pages are chunked separately, so each chunk belongs to exactly one page and its citation is exact. Within a page, each chunk repeats the last 20 words of the one before, so a sentence cut at the end of one chunk can still be whole in the next.

nomic-embed-text expects a label on every text, `search_document: ` or `search_query: `. The app adds them when it creates embeddings, and doesn't store them with the text. `/embed` sends the text as it is.

## Stored documents

Documents are saved in one SQLite file, `data/docubeacon.db`, and are still there after a restart. SQLite is part of the app, so there is nothing to install. Git ignores the `data/` folder. The PDFs themselves aren't kept, only their text and embeddings.

- To remove one document, click the × next to it on the page. To remove all of them, stop the app and delete the file.
- After changing the chunk or prefix settings, upload the documents again so that they use the new values.
- Embeddings from different models can't be compared. If you change `Ollama:EmbeddingModel` while documents are stored, the app stops at startup and tells you to change it back or delete the file. Set the two prefixes to match the new model as well.

## Settings

Change these in `appsettings.json`, or with environment variables such as `Ollama__ChatModel`:

| Setting | Default | Purpose |
| --- | --- | --- |
| `Storage:DatabasePath` | `data/docubeacon.db` | The SQLite file. A relative path starts at the app's folder |
| `Ollama:Endpoint` | `http://localhost:11434` | Where Ollama runs |
| `Ollama:ChatModel` | `llama3.1` | Model that writes answers |
| `Ollama:EmbeddingModel` | `nomic-embed-text` | Model that creates embeddings |
| `Ollama:DocumentPrefix` | `search_document: ` | Label added to stored text for the embedding model |
| `Ollama:QueryPrefix` | `search_query: ` | Label added to questions for the embedding model |
| `Ollama:TimeoutSeconds` | `300` | Longest wait for one Ollama call |
| `Rag:ChunkSizeWords` | `100` | Words per chunk |
| `Rag:ChunkOverlapWords` | `20` | Words repeated between neighbouring chunks. Must be less than the chunk size |
| `Rag:TopK` | `3` | Chunks retrieved per question |
| `Rag:EmbeddingBatchSize` | `16` | Chunks sent to Ollama per embedding call |
| `Rag:MaxQuestionLength` | `2000` | Longest question, in characters |
| `Upload:MaxFileSizeMb` | `20` | Size limit per PDF |
| `Upload:MaxFilesPerRequest` | `10` | Files per upload |

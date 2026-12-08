# RAG API

A retrieval-augmented generation (RAG) API built with ASP.NET Core (.NET 10). It loads
your `.txt`, `.md` and `.pdf` files, splits them into chunks, embeds them with a local
Ollama model and stores the vectors in Qdrant. Questions are answered by a local LLM
using only the most relevant chunks as context.

Everything runs locally: no external AI service or API key is needed.

## How it works

**Loading documents** (`POST /api/documents/load`)

1. Every `.txt`, `.md` and `.pdf` file in the given folder is hashed (SHA-256).
2. Files whose hash is already in the database or in Qdrant are skipped, so loading the
   same folder twice does nothing new.
3. Each new file is read. PDFs are read page by page in reading order, keeping line and
   paragraph breaks (PdfPig's `ContentOrderTextExtractor`).
4. Each page (or the whole `.txt`/`.md` file) is split into overlapping chunks
   (`ChunkSize` / `ChunkOverlap`), trying paragraph breaks first, then lines, then words.
   Chunks never span two pages, so each one knows its page number.
5. The chunks are embedded with Ollama (`EmbedModel`) and stored in Qdrant, along with
   the document's id, name and hash, and the chunk's page number.
6. A `DocumentRecord` is saved to SQL Server. Vectors are written first, so if that step
   fails the file isn't marked as loaded and is retried next time.

**Asking a question** (`POST /api/ask`)

1. The question is embedded with the same model.
2. Qdrant returns up to `TopK` of the most similar chunks, ignoring any that score
   below `MinScore`. If none pass, the API answers `404` without calling the model, so
   it doesn't make up an answer from irrelevant text.
3. The chunks are numbered and passed to the chat model (`LlmModel`) at temperature 0,
   with a short worked example of the expected format. It is told to answer in full
   sentences using only those chunks, cite them as `[1]`, `[2]`, and not add outside
   facts. If the chunks don't contain the answer, the API returns `404` instead of a guess.
   A reply that is only citation numbers is retried once, then treated as no answer.
4. The response contains the answer and the numbered sources, so every citation can be
   checked.

At startup, a background service preloads both Ollama models so the first request
doesn't wait for them to load.

## Tech stack

| Part | Used for |
|---|---|
| ASP.NET Core minimal APIs (.NET 10) | HTTP API |
| [Ollama](https://ollama.com) | Embeddings (`nomic-embed-text`) and answers (`qwen2.5:3b`) |
| [Qdrant](https://qdrant.tech) | Vector storage and similarity search |
| SQL Server + EF Core 10 | Records of which documents are loaded |
| Microsoft.Extensions.AI | `IChatClient` abstraction over Ollama |
| PdfPig | PDF text extraction |
| Scalar | Interactive API docs in Development |

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- [Ollama](https://ollama.com/download), with the two models pulled:
  ```bash
  ollama pull nomic-embed-text
  ollama pull qwen2.5:3b
  ```
- Qdrant, for example in Docker (the app talks to the gRPC port, 6334):
  ```bash
  docker run -d --name qdrant -p 6333:6333 -p 6334:6334 qdrant/qdrant
  ```
- SQL Server, for example in Docker:
  ```bash
  docker run -d --name sqlserver -e "ACCEPT_EULA=Y" -e "MSSQL_SA_PASSWORD=<your-password>" \
    -p 1433:1433 mcr.microsoft.com/mssql/server:2022-latest
  ```
- The EF Core CLI, to create the database:
  ```bash
  dotnet tool install --global dotnet-ef
  ```

## Getting started

1. **Create your settings file.** `appsettings.json` is git-ignored because it holds your
   connection string. Copy the committed template and fill it in (see
   [Configuration](#configuration)):
   ```bash
   cp appsettings.example.json appsettings.json
   ```
2. **Create the database:**
   ```bash
   dotnet ef database update
   ```
3. **Run the API:**
   ```bash
   dotnet run
   ```
   It listens on `http://localhost:5165` (or `https://localhost:7008` with
   `dotnet run --launch-profile https`).
4. **Open the API docs** at <http://localhost:5165/scalar/v1> to try the endpoints in the
   browser.

## Configuration

Settings live in `appsettings.json`. A working local setup looks like this:

```json
{
  "ConnectionStrings": {
    "Default": "Server=localhost,1433;Database=RagDb;User Id=sa;Password=<your-password>;TrustServerCertificate=True;Encrypt=True;"
  },
  "RagConfig": {
    "OllamaUrl": "http://localhost:11434",
    "EmbedModel": "nomic-embed-text",
    "DocumentPrefix": "search_document:",
    "QueryPrefix": "search_query:",
    "LlmModel": "qwen2.5:3b",
    "ChunkSize": 800,
    "ChunkOverlap": 100,
    "TopK": 4,
    "MinScore": 0.6,
    "QdrantHost": "localhost",
    "QdrantPort": 6334,
    "QdrantCollection": "documents"
  }
}
```

| Setting | Meaning |
|---|---|
| `ConnectionStrings:Default` | SQL Server connection string. |
| `OllamaUrl` | Base URL of the Ollama server. |
| `EmbedModel` | Ollama model used for embeddings. |
| `DocumentPrefix` / `QueryPrefix` | Task prefixes that `nomic-embed-text` expects. Set both to `""` for models that don't use them. |
| `LlmModel` | Ollama model that writes the answers. |
| `ChunkSize` | Maximum characters per chunk. Must be greater than 0. |
| `ChunkOverlap` | Characters from the end of each chunk repeated at the start of the next, so context isn't lost at the boundary. |
| `TopK` | The most chunks given to the model for each question. |
| `MinScore` | Minimum cosine similarity (0 to 1) for a chunk to be used. Defaults to `0.6`. Raise it if answers draw on irrelevant text; lower it if reasonable questions get `404`. |
| `QdrantHost` / `QdrantPort` | Qdrant address. 6334 is the gRPC port the client uses (6333 is REST). |
| `QdrantCollection` | Qdrant collection name. It's created automatically on the first load, sized to the embedding model. |

Changing `EmbedModel` after documents are loaded needs a new collection, because
vectors from different models (and different sizes) can't be mixed.

## API

| Method | Route | Body | Does |
|---|---|---|---|
| `POST` | `/api/documents/load` | `{ "directoryPath": "/path/to/folder" }` | Loads every new `.txt`, `.md` and `.pdf` file in a folder on the server. |
| `POST` | `/api/ask` | `{ "question": "..." }` | Answers a question from the loaded documents, with the sources it used. |
| `DELETE` | `/api/documents/{documentId}` | none | Deletes a document's record and all of its chunks. |

`RAG.http` has ready-made requests for all three, runnable from VS Code (REST Client
extension), Visual Studio or Rider.

### Responses

Every endpoint answers in one of two shapes.

**Success**: the status code (usually `200`), a message, and `data` when there is a value:

```json
{
  "message": "Loaded 2 document(s), skipped 1 already loaded, 0 empty.",
  "data": { "loaded": 2, "skipped": 1, "empty": 0 }
}
```

`/api/ask` returns the answer with numbered sources. A `[n]` in the answer refers to the
source with `"number": n`. `pageNumber` is set for PDFs and `null` for `.txt`/`.md` files:

```json
{
  "message": "Answer generated successfully.",
  "data": {
    "answer": "The warranty lasts two years [1] and covers parts and labour [2].",
    "sources": [
      {
        "number": 1,
        "documentId": "3f2b8c1e-4d5a-4f6b-9c7d-8e9f0a1b2c3d",
        "documentName": "warranty.pdf",
        "chunkNumber": 3,
        "pageNumber": 2,
        "score": 0.82,
        "snippet": "All products are covered by a two-year warranty from the date of…"
      }
    ]
  }
}
```

**Failure**: a standard [ProblemDetails](https://www.rfc-editor.org/rfc/rfc9457) body:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Not Found",
  "status": 404,
  "detail": "Directory not found: /no/such/dir"
}
```

| Status | When |
|---|---|
| `400 Bad Request` | A required field is missing or blank. |
| `404 Not Found` | The folder or document doesn't exist. When asking: no loaded document scores above `MinScore`, or the most relevant chunks don't contain the answer. |
| `503 Service Unavailable` | Ollama or Qdrant can't be reached. |

Services return a `Result` / `Result<T>` (`Domain/Utility/Result.cs`) carrying the outcome
and an HTTP status, and `ToHttpResult()` (`Host/Extensions/ResultExtensions.cs`) turns it
into one of the shapes above. Unexpected exceptions also come back as ProblemDetails.

## Project structure

```
Application/
  Interfaces/        Service contracts (IDocumentLoader, IEmbeddingService, IVectorStore, ...)
  Services/          RAGService: load, ask and delete workflows
Domain/              Entities, config and result types (DocumentRecord, RagConfig, Result)
Host/
  Contracts/         Request and response bodies
  Endpoints/         Route definitions (RagEndpoints)
  Extensions/        Result → HTTP response mapping
Infrastructure/
  Persistence/       EF Core DbContext
  Service/           Ollama, Qdrant, document loading, text splitting, model warm-up
Migrations/          EF Core migrations
eval/                Answer-quality evaluation script (see below)
Program.cs           Service registration and request pipeline
```

## Evaluating answers

`eval/run_eval.py` asks a fixed list of questions through `/api/ask` and checks each
response, so you can tell whether a change (prompt, model, chunk size, `MinScore`, `TopK`)
made answers better or broke one that used to work.

```bash
cp eval/questions.example.json eval/questions.json   # then write questions about your documents
python3 eval/run_eval.py                              # app running, documents loaded
python3 eval/run_eval.py --url http://localhost:5199  # different port
```

Each question has an `expect` of `answer` or `no_answer`:

- **`answer`** passes when the response is `200`, the answer cites at least one source,
  every entry in `must_contain` appears in it (case-insensitive; an entry that is a list
  passes if any one option appears) and, if `must_cite` is set, a cited source's document
  name contains that text.
- **`no_answer`** passes when the response is `404`.

It prints a pass/fail line per question, saves the full answers and sources to
`eval/results/`, and exits with `1` if anything failed. `eval/questions.json` and
`eval/results/` are gitignored because they quote your documents.

## Notes

- **The load endpoint reads a path on the server**, from any folder the app's process can
  access. Don't expose it beyond your own machine without restricting it to a fixed
  documents folder or switching to file uploads.
- **Error details include internal messages.** `503` responses contain the raw exception
  message, which is useful during development but worth replacing outside it.
- **The models stay loaded.** The warm-up asks Ollama to keep both models in memory
  indefinitely (`keep_alive: -1`).
- **Scanned PDFs aren't supported.** A PDF that is only images has no text to extract (there's
  no OCR), so it's counted as empty when loading.
- **Reload after changing how documents are read.** Loading skips any file whose contents
  were loaded before, so changes to extraction or chunking only apply to existing files
  after you delete them (`DELETE /api/documents/{id}`) and load them again.
- `RagConfig.StorePath` isn't used anymore; vectors are stored in Qdrant.

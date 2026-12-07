using System.Net;
using Grpc.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using RAG.Application.Dto;
using RAG.Application.Interfaces;
using RAG.Domain;
using RAG.Domain.Utility;
using RAG.Infrastructure.Persistence;

namespace RAG.Application.Services
{
    public class RAGService(
        IDocumentLoader documentLoader,
        IEmbeddingService embeddingService,
        IRecursiveSplitterService splitterService,
        IVectorStore vectorStore,
        IChatClient chatClient,
        IOptions<RagConfig> options,
        AppDbContext appDbContext)
    {
        private readonly RagConfig config = options.Value;

        /// <summary>On success, Value holds how many files were loaded, skipped and empty.</summary>
        public async Task<Result<LoadDocumentsSummary>> LoadDocumentAsync(string directoryPath, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(directoryPath))
            {
                return Result.Failure<LoadDocumentsSummary>("path is needed to upload document", HttpStatusCode.BadRequest);
            }
            if (!Directory.Exists(directoryPath))
            {
                return Result.Failure<LoadDocumentsSummary>($"Directory not found: {directoryPath}", HttpStatusCode.NotFound);
            }

            int loaded = 0, skipped = 0, empty = 0;

            var files = Directory.EnumerateFiles(directoryPath)
                .Where(f => documentLoader.Extensions.Contains(Path.GetExtension(f)));

            try
            {
                foreach (var filePath in files)
                {
                    string fileHash;
                    await using (var stream = File.OpenRead(filePath))
                    {
                        fileHash = await documentLoader.HashDocumentAsync(stream, cancellationToken);
                    }

                    var alreadyLoaded = await appDbContext.DocumentsRecords
                        .AnyAsync(record => record.DocumentHash == fileHash, cancellationToken);

                    var alreadyLoadedVector = await vectorStore.DocumentExistsAsync(fileHash, cancellationToken);

                    if (alreadyLoaded || alreadyLoadedVector)
                    {
                        skipped++;
                        continue;
                    }

                    // Split page by page so every chunk knows which page it came from.
                    // (Chunks never span two pages; .txt/.md files are a single "page".)
                    var chunks = documentLoader.Load(filePath)
                        .SelectMany(page => splitterService.Split(page.Text)
                            .Select(text => new DocumentChunk(text, page.PageNumber)))
                        .ToList();

                    // No text at all, e.g. an empty file or a scanned PDF with no text layer.
                    if (chunks.Count == 0)
                    {
                        empty++;
                        continue;
                    }

                    var embeddings = await embeddingService.EmbedDocumentsAsync([.. chunks.Select(c => c.Text)]);

                    var record = new DocumentRecord(Guid.NewGuid(), Path.GetFileName(filePath), fileHash);

                    // Write the vectors first: if that fails, no record is saved and the file
                    // will be retried next time instead of being skipped as "already loaded".
                    await vectorStore.UpsertAsync(
                        record.DocumentId, record.DocumentName, record.DocumentHash, chunks, embeddings, cancellationToken);

                    record.TotalDocumentChunk = chunks.Count;
                    record.UpdateStatus(nameof(UploadStatusEnum.Uploaded));

                    appDbContext.DocumentsRecords.Add(record);
                    await appDbContext.SaveChangesAsync(cancellationToken);
                    loaded++;
                }
            }
            catch (Exception ex) when (IsServiceUnavailable(ex))
            {
                // Files finished before the failure stay loaded and are skipped on the next run.
                return Result.Failure<LoadDocumentsSummary>(
                    $"A backing service is unavailable ({ex.Message}). Loaded {loaded} document(s) before it failed.",
                    HttpStatusCode.ServiceUnavailable);
            }

            var summary = new LoadDocumentsSummary(loaded, skipped, empty);
            return Result.Success(
                summary,
                $"Loaded {loaded} document(s), skipped {skipped} already loaded, {empty} empty.");
        }

        private const int SnippetLength = 200;

        /// <summary>On success, Value holds the answer and the numbered sources it cites.</summary>
        public async Task<Result<AskResponseDto>> AskAsync(string question, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(question))
            {
                return Result.Failure<AskResponseDto>("A question is required.", HttpStatusCode.BadRequest);
            }

            try
            {
                var queryEmbedding = await embeddingService.EmbedQueryAsync(question);
                var hits = await vectorStore.SearchAsync(queryEmbedding, config.TopK, cancellationToken);

                // With a score threshold, no hits means nothing relevant, not necessarily
                // an empty store. Answering anyway would invite a made-up answer.
                if (hits.Count == 0)
                {
                    return Result.Failure<AskResponseDto>(
                        "No loaded document is relevant enough to answer this question.",
                        HttpStatusCode.NotFound);
                }

                // Number each chunk so the model can cite it and the caller can match
                // "[2]" in the answer to Sources[1].
                var sources = hits
                    .Select((h, i) => new SourceDto(
                        Number: i + 1,
                        DocumentId: h.DocumentId,
                        DocumentName: h.DocumentName,
                        ChunkNumber: h.ChunkNumber,
                        PageNumber: h.PageNumber,
                        Score: h.Score,
                        Snippet: ToSnippet(h.Text)))
                    .ToList();

                var context = string.Join("\n\n", hits.Select((h, i) =>
                    $"[{i + 1}] (from {h.DocumentName}{(h.PageNumber is int p ? $", page {p}" : "")})\n{h.Text}"));

                var messages = AnswerPrompt.Build(question, context);

                // Temperature 0: the most likely answer every time, not creative variation.
                // It also makes evaluation runs repeatable.
                var chatOptions = new ChatOptions { Temperature = 0 };

                var answer = (await chatClient.GetResponseAsync(messages, chatOptions, cancellationToken)).Text.Trim();

                // Safety net: small models sometimes reply with only "[1]". Retry once with a
                // reminder; if that fails too, treat it as no answer rather than return it.
                if (!AnswerPrompt.HasSubstance(answer))
                {
                    messages.Add(new(ChatRole.Assistant, answer));
                    messages.Add(new(ChatRole.User, AnswerPrompt.RetryReminder));
                    answer = (await chatClient.GetResponseAsync(messages, chatOptions, cancellationToken)).Text.Trim();

                    if (!AnswerPrompt.HasSubstance(answer))
                    {
                        answer = AnswerPrompt.NoAnswer;
                    }
                }

                if (AnswerPrompt.IsNoAnswer(answer))
                {
                    return Result.Failure<AskResponseDto>(
                        "The loaded documents don't contain the answer to this question.",
                        HttpStatusCode.NotFound);
                }

                return Result.Success(new AskResponseDto(answer, sources), "Answer generated successfully.");
            }
            catch (Exception ex) when (IsServiceUnavailable(ex))
            {
                return Result.Failure<AskResponseDto>($"A backing service is unavailable ({ex.Message}).", HttpStatusCode.ServiceUnavailable);
            }
        }

        // First SnippetLength characters, cut back to a word boundary, with line breaks flattened.
        private static string ToSnippet(string text)
        {
            var flat = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (flat.Length <= SnippetLength) return flat;

            var cut = flat.LastIndexOf(' ', SnippetLength);
            return flat[..(cut > 0 ? cut : SnippetLength)] + "…";
        }

        public async Task<Result> DeleteAsync(Guid documentId, CancellationToken cancellationToken)
        {
            // FindAsync takes key values as an array; passing the token loose would be
            // treated as a second key value and throw.
            var documentRecord = await appDbContext.DocumentsRecords.FindAsync([documentId], cancellationToken);
            if (documentRecord == null)
            {
                return Result.Failure("document not available", HttpStatusCode.NotFound);
            }

            try
            {
                var vectorResult = await vectorStore.DeletePointAsync(documentRecord.DocumentHash, cancellationToken);

                // NotFound just means there were no vectors left to remove; still delete the record.
                if (vectorResult.IsFailure && vectorResult.Status != HttpStatusCode.NotFound)
                {
                    return vectorResult;
                }
            }
            catch (Exception ex) when (IsServiceUnavailable(ex))
            {
                return Result.Failure($"Vector store is unavailable ({ex.Message}).", HttpStatusCode.ServiceUnavailable);
            }

            appDbContext.DocumentsRecords.Remove(documentRecord);
            await appDbContext.SaveChangesAsync(cancellationToken);
            return Result.Success("Document deleted successfully", HttpStatusCode.OK);
        }

        // Ollama is reached over HTTP and Qdrant over gRPC; these are the "service is down
        // or unreachable" errors worth reporting as a Result. Anything else is a bug and
        // should still throw.
        private static bool IsServiceUnavailable(Exception ex) =>
            ex is HttpRequestException || (ex is RpcException rpc && rpc.StatusCode == Grpc.Core.StatusCode.Unavailable);
    }
}

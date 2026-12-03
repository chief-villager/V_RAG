using System.Diagnostics;
using System.Net;
using Grpc.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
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

                    var text = documentLoader.Load(filePath);
                    if (string.IsNullOrWhiteSpace(text))
                    {
                        empty++;
                        continue;
                    }

                    var chunks = splitterService.Split(text);
                    var embeddings = await embeddingService.EmbedDocumentsAsync(chunks);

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

        /// <summary>On success, Value holds the model's answer.</summary>
        public async Task<Result<string>> AskAsync(string question, CancellationToken cancellationToken)
        {
            var totalTimer = Stopwatch.StartNew();

            if (string.IsNullOrWhiteSpace(question))
            {
                return Result.Failure<string>("A question is required.", HttpStatusCode.BadRequest);
            }

            try
            {
                var embeddingTimer = Stopwatch.StartNew();

                var queryEmbedding = await embeddingService.EmbedQueryAsync(question);

                embeddingTimer.Stop();

                var retrievalTimer = Stopwatch.StartNew();
                var hits = await vectorStore.SearchAsync(queryEmbedding, config.TopK, cancellationToken);

                retrievalTimer.Stop();
                if (hits.Count == 0)
                {
                    return Result.Failure<string>("No documents have been loaded yet.", HttpStatusCode.NotFound);
                }

                var context = string.Join("\n\n---\n\n", hits.Select(h => $"[{h.DocumentName}]\n{h.Text}"));

                List<ChatMessage> messages =
                [
                    new(ChatRole.System,
                        "Answer the question using only the context below. " +
                        "If the context doesn't contain the answer, say you don't know.\n\n" +
                        $"Context:\n{context}"),
                    new(ChatRole.User, question),
                ];

                var llmTimer = Stopwatch.StartNew();

                var response = await chatClient.GetResponseAsync(messages, cancellationToken: cancellationToken);

                llmTimer.Stop();
                totalTimer.Stop();
                Console.WriteLine("$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$");
                Console.WriteLine($"Embedding: {embeddingTimer.ElapsedMilliseconds}ms");
                Console.WriteLine($"Retrieval: {retrievalTimer.ElapsedMilliseconds}ms");
                Console.WriteLine($"LLM generation: {llmTimer.ElapsedMilliseconds}ms");
                Console.WriteLine($"Total: {totalTimer.ElapsedMilliseconds}ms");
                Console.WriteLine("$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$$");

                return Result.Success(response.Text, "Answer generated");
            }
            catch (Exception ex) when (IsServiceUnavailable(ex))
            {
                return Result.Failure<string>($"A backing service is unavailable ({ex.Message}).", HttpStatusCode.ServiceUnavailable);
            }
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

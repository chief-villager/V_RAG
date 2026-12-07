using System.Net;
using Microsoft.Extensions.Options;
using Qdrant.Client;
using Qdrant.Client.Grpc;
using RAG.Application.Interfaces;
using RAG.Domain;
using RAG.Domain.Utility;

namespace RAG.Infrastructure.Service
{
    public class QdrantVectorStore(QdrantClient qdrant, IOptions<RagConfig> options) : IVectorStore
    {
        private const string TextKey = "text";
        private const string DocumentIdKey = "document_id";
        private const string DocumentNameKey = "document_name";
        private const string DocumentHashKey = "document_hash";
        private const string TotalDocumentChunk = "Total_DocumentChunk";
        private const string PageNumberKey = "page_number";

        private readonly string collection = options.Value.QdrantCollection;
        private readonly float minScore = options.Value.MinScore;

        // Registered as a singleton, so this is checked once per app run, not per call.
        private readonly SemaphoreSlim collectionLock = new(1, 1);
        private bool collectionReady;

        public async Task UpsertAsync(
            Guid documentId,
            string documentName,
            string documentHash,
            IReadOnlyList<DocumentChunk> chunks,
            IReadOnlyList<float[]> embeddings,
            CancellationToken cancellationToken)
        {
            if (chunks.Count != embeddings.Count)
                throw new ArgumentException("Each chunk needs exactly one embedding.", nameof(embeddings));
            if (chunks.Count == 0)
                return;

            // The vector size comes from the embedding model, so create the collection on first use.
            await EnsureCollectionAsync((ulong)embeddings[0].Length, cancellationToken);

            var points = chunks.Select((chunk, i) =>
            {
                var point = new PointStruct
                {
                    Id = Guid.NewGuid(),
                    Vectors = embeddings[i],
                    Payload =
                    {
                        [TextKey] = chunk.Text,
                        [DocumentIdKey] = documentId.ToString(),
                        [DocumentNameKey] = documentName,
                        // Stored on every chunk so a document can be found or deleted by its hash.
                        [DocumentHashKey] = documentHash,
                        [TotalDocumentChunk] = (i + 1).ToString()
                    },
                };
                // Only PDFs have pages; leave the field out for .txt/.md chunks.
                if (chunk.PageNumber is int page)
                {
                    point.Payload[PageNumberKey] = page;
                }
                return point;
            }).ToList();

            await qdrant.UpsertAsync(collection, points, cancellationToken: cancellationToken);
        }

        public async Task<IReadOnlyList<ChunkSearchResult>> SearchAsync(
            float[] queryEmbedding,
            int topK,
            CancellationToken cancellationToken)
        {
            if (!await qdrant.CollectionExistsAsync(collection, cancellationToken))
                return [];

            // payloadSelector: true is needed, otherwise the chunk text isn't returned.
            var hits = await qdrant.QueryAsync(
                collection,
                query: queryEmbedding,
                limit: (ulong)topK,
                payloadSelector: true,
                scoreThreshold: minScore,
                cancellationToken: cancellationToken);

            return [.. hits.Select(h => new ChunkSearchResult(
                h.Payload[TextKey].StringValue,
                h.Payload[DocumentNameKey].StringValue,
                h.Score,
                // Read defensively: chunks stored by older versions may lack these fields.
                h.Payload.TryGetValue(DocumentIdKey, out var id) && Guid.TryParse(id.StringValue, out var docId)
                    ? docId : null,
                h.Payload.TryGetValue(TotalDocumentChunk, out var n) && int.TryParse(n.StringValue, out var chunkNo)
                    ? chunkNo : null,
                h.Payload.TryGetValue(PageNumberKey, out var pg) && pg.HasIntegerValue
                    ? (int)pg.IntegerValue : null))];
        }

        public async Task<bool> DocumentExistsAsync(string documentHash, CancellationToken cancellationToken)
        {
            // Scrolling a collection that doesn't exist yet throws, and on the very
            // first load nothing has created it.
            if (!await qdrant.CollectionExistsAsync(collection, cancellationToken))
                return false;

            var result = await qdrant.ScrollAsync(
                collection,
                filter: ByHash(documentHash),
                limit: 1,
                payloadSelector: false,
                vectorsSelector: false,
                cancellationToken: cancellationToken);

            return result.Result.Count > 0;
        }

        public async Task<Result> DeletePointAsync(string documentHash, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(documentHash))
            {
                return Result.Failure("document hash is required", HttpStatusCode.BadRequest);
            }
            if (!await DocumentExistsAsync(documentHash, cancellationToken))
            {
                return Result.Failure("Document does not exist", HttpStatusCode.NotFound);
            }

            await qdrant.DeleteAsync(collection, ByHash(documentHash), cancellationToken: cancellationToken);
            return Result.Success("Points deleted successfully", HttpStatusCode.OK);
        }

        private static Filter ByHash(string documentHash) =>
            Conditions.MatchKeyword(DocumentHashKey, documentHash);

        private async Task EnsureCollectionAsync(ulong vectorSize, CancellationToken cancellationToken)
        {
            if (collectionReady) return;

            await collectionLock.WaitAsync(cancellationToken);
            try
            {
                if (collectionReady) return;

                if (!await qdrant.CollectionExistsAsync(collection, cancellationToken))
                {
                    // Embeddings are normalized in EmbeddingService, so cosine is the right metric.
                    await qdrant.CreateCollectionAsync(
                        collection,
                        new VectorParams { Size = vectorSize, Distance = Distance.Cosine },
                        cancellationToken: cancellationToken);
                }
                collectionReady = true;
            }
            finally
            {
                collectionLock.Release();
            }
        }
    }
}

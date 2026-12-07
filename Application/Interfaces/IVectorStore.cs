using RAG.Domain;
using RAG.Domain.Utility;

namespace RAG.Application.Interfaces
{
    public interface IVectorStore
    {
        /// <summary>Stores each chunk (with its page number, if any) and its embedding. chunks and embeddings must be the same length.</summary>
        Task UpsertAsync(
            Guid documentId,
            string documentName,
            string documentHash,
            IReadOnlyList<DocumentChunk> chunks,
            IReadOnlyList<float[]> embeddings,
            CancellationToken cancellationToken);

        Task<IReadOnlyList<ChunkSearchResult>> SearchAsync(
            float[] queryEmbedding,
            int topK,
            CancellationToken cancellationToken);

        /// <summary>True if any chunk of the document with this hash is stored.</summary>
        Task<bool> DocumentExistsAsync(string documentHash, CancellationToken cancellationToken);

        /// <summary>Deletes every chunk of the document with this hash. NotFound if there are none.</summary>
        Task<Result> DeletePointAsync(string documentHash, CancellationToken cancellationToken);
    }
}

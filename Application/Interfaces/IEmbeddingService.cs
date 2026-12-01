namespace RAG.Application.Interfaces
{
    public interface IEmbeddingService
    {
        Task<List<float[]>> EmbedDocumentsAsync(IReadOnlyList<string> texts);

        Task<float[]> EmbedQueryAsync(string query);
    }
}

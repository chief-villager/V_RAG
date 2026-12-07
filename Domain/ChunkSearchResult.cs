namespace RAG.Domain
{
    /// <summary>A chunk returned from a similarity search, with its score (higher = more similar).</summary>
    /// <param name="DocumentId">Null for chunks stored without a valid document id.</param>
    /// <param name="ChunkNumber">1-based position in the document; null for chunks stored without one.</param>
    /// <param name="PageNumber">PDF page the chunk came from; null for .txt/.md files and older chunks.</param>
    public record ChunkSearchResult(
        string Text,
        string DocumentName,
        float Score,
        Guid? DocumentId,
        int? ChunkNumber,
        int? PageNumber);
}

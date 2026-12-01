namespace RAG.Domain
{
    /// <summary>A chunk returned from a similarity search, with its score (higher = more similar).</summary>
    public record ChunkSearchResult(string Text, string DocumentName, float Score);
}

namespace RAG.Domain
{
    /// <summary>What happened to the files in a directory during a load.</summary>
    public record LoadDocumentsSummary(int Loaded, int Skipped, int Empty);
}

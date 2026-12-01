namespace RAG.Host.Contracts
{
    /// <summary>A folder on the server whose .txt, .md and .pdf files should be loaded.</summary>
    public record LoadDocumentsRequest(string DirectoryPath);

    public record AskRequest(string Question);
}

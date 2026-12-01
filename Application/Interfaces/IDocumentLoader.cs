namespace RAG.Application.Interfaces
{
    public interface IDocumentLoader
    {
        IReadOnlySet<string> Extensions { get; }

        string Load(string path);

        Task<string> HashDocumentAsync(Stream stream, CancellationToken cancellationToken);

        bool CompareHash(string newHash, string existingHash);
    }
}

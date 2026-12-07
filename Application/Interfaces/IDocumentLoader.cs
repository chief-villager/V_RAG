using RAG.Domain;

namespace RAG.Application.Interfaces
{
    public interface IDocumentLoader
    {
        IReadOnlySet<string> Extensions { get; }

        /// <summary>
        /// Reads a file's text. PDFs return one entry per page (numbered from 1);
        /// .txt and .md files return a single entry with no page number.
        /// </summary>
        IReadOnlyList<DocumentPage> Load(string path);

        Task<string> HashDocumentAsync(Stream stream, CancellationToken cancellationToken);

        bool CompareHash(string newHash, string existingHash);
    }
}

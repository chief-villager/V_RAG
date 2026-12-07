using System.Security.Cryptography;
using RAG.Application.Interfaces;
using RAG.Domain;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace RAG.Infrastructure.Service
{
    public class DocumentLoader : IDocumentLoader
    {
        private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase) { ".txt", ".md", ".pdf" };

        // page.Text returns each page as one long line with no breaks, so the splitter
        // can't find paragraphs and cuts chunks mid-sentence. ContentOrderTextExtractor
        // keeps line breaks and marks likely paragraphs with "\n\n", which is the first
        // separator RecursiveSplitterService tries.
        private static readonly ContentOrderTextExtractor.Options PdfTextOptions = new()
        {
            SeparateParagraphsWithDoubleNewline = true,
            ReplaceWhitespaceWithSpace = true,
        };

        public IReadOnlySet<string> Extensions => SupportedExtensions;

        public IReadOnlyList<DocumentPage> Load(string path)
        {
            if (Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
            {
                return LoadPdf(path);
            }

            return [new DocumentPage(null, Normalize(File.ReadAllText(path)))];
        }

        private static List<DocumentPage> LoadPdf(string path)
        {
            using var pdf = PdfDocument.Open(path);
            return [.. pdf.GetPages().Select(page => new DocumentPage(
                page.Number,
                Normalize(ContentOrderTextExtractor.GetText(page, PdfTextOptions))))];
        }

        // So "\n\n" paragraph splits work on files with Windows line endings.
        private static string Normalize(string text) => text.Replace("\r\n", "\n");

        public async Task<string> HashDocumentAsync(Stream stream, CancellationToken cancellationToken)
        {
            var hash = await SHA256.HashDataAsync(stream, cancellationToken);
            return Convert.ToHexString(hash);
        }

        // Hex strings: compare case-insensitively so "ab12" and "AB12" match.
        public bool CompareHash(string newHash, string existingHash) =>
            string.Equals(newHash, existingHash, StringComparison.OrdinalIgnoreCase);
    }
}

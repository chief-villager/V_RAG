using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Intrinsics.Arm;
using System.Security.Cryptography;
using System.Threading.Tasks;
using RAG.Application.Interfaces;
using UglyToad.PdfPig;

namespace RAG.Infrastructure.Service
{
    public class DocumentLoader : IDocumentLoader
    {
        private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase) { ".txt", ".md", ".pdf" };

        public IReadOnlySet<string> Extensions => SupportedExtensions;


        public string Load(string path)
        {
            var text = Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase)
                ? LoadPdf(path)
                : File.ReadAllText(path);
            return text.Replace("\r\n", "\n");  // so "\n\n" paragraph splits work on Windows files
        }


        private static string LoadPdf(string path)
        {
            using var pdf = PdfDocument.Open(path);
            return string.Join("\n\n", pdf.GetPages().Select(p => p.Text));
        }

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
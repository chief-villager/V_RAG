using System.Net;
using System.Diagnostics.CodeAnalysis;
using RAG.Domain.Utility;

namespace RAG.Domain
{
    public class DocumentRecord
    {
        public Guid DocumentId { get; set; }
        public required string DocumentName { get; set; }
        public required string DocumentHash { get; set; }
        public required string DocumentUploadStatus { get; set; }
        public int TotalDocumentChunk { get; set; }

        // Every parameter name must match a property name (ignoring case) so EF Core can
        // use this constructor when it reads rows back; otherwise every query fails.
        // [SetsRequiredMembers] lets callers use it without an object initializer.
        [SetsRequiredMembers]
        public DocumentRecord(
            Guid documentId,
            string documentName,
            string documentHash,
            string documentUploadStatus = nameof(UploadStatusEnum.Pending))
        {
            DocumentId = documentId;
            DocumentName = documentName;
            DocumentHash = documentHash;
            DocumentUploadStatus = documentUploadStatus;
        }

        public Result UpdateStatus(string status)
        {
            if (string.IsNullOrWhiteSpace(status))
            {
                return Result.Failure("status parameter is required", HttpStatusCode.BadRequest);
            }
            if (!Enum.TryParse<UploadStatusEnum>(status, ignoreCase: true, out var parsed)
                || !Enum.IsDefined(parsed))
            {
                return Result.Failure($"'{status}' is not a valid upload status", HttpStatusCode.BadRequest);
            }

            // Store the enum's own spelling so the column always holds "Pending" / "Uploaded".
            DocumentUploadStatus = parsed.ToString();
            return Result.Success($"Status set to {DocumentUploadStatus}", HttpStatusCode.OK);
        }
    }
}

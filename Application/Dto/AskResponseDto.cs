namespace RAG.Application.Dto
{
    /// <summary>
    /// The model's answer plus the chunks it was given. The answer cites them by
    /// <see cref="SourceDto.Number"/>, e.g. "[1]".
    /// </summary>
    public record AskResponseDto(
        string Answer,
        IReadOnlyList<SourceDto> Sources);

    /// <summary>One retrieved chunk that was passed to the model as context.</summary>
    /// <param name="Number">The number the answer uses to cite this source, e.g. [1].</param>
    /// <param name="DocumentId">The document's id, usable with DELETE /api/documents/{id}.</param>
    /// <param name="ChunkNumber">Position of the chunk within its document (1-based), if known.</param>
    /// <param name="PageNumber">PDF page the chunk came from; null for .txt/.md files.</param>
    /// <param name="Score">Cosine similarity to the question (higher = more relevant).</param>
    /// <param name="Snippet">The start of the chunk's text, for display.</param>
    public record SourceDto(
        int Number,
        Guid? DocumentId,
        string DocumentName,
        int? ChunkNumber,
        int? PageNumber,
        float Score,
        string Snippet);
}

namespace RAG.Domain
{
    /// <summary>Text from one page of a PDF, or the whole of a .txt/.md file (PageNumber null).</summary>
    public record DocumentPage(int? PageNumber, string Text);

    /// <summary>A chunk to embed and store, with the page it came from (null for .txt/.md).</summary>
    public record DocumentChunk(string Text, int? PageNumber);
}

namespace RAG.Application.Interfaces
{
    public interface IRecursiveSplitterService
    {
        /// <summary>Splits text into chunks using ChunkSize and ChunkOverlap from RagConfig.</summary>
        List<string> Split(string text);
    }
}

namespace RAG.Domain
{
    public class RagConfig
    {
        public required string StorePath { get; set; }
        public required string OllamaUrl { get; set; }
        public required string EmbedModel { get; set; }
        // nomic-embed-text expects these task prefixes; set both to "" for models that don't.
        public required string DocumentPrefix { get; set; }
        public required string QueryPrefix { get; set; }
        public required string LlmModel { get; set; }
        public int ChunkSize { get; set; }
        public int ChunkOverlap { get; set; }
        public int TopK { get; set; }

        public string QdrantHost { get; set; } = "localhost";
        // 6334 is Qdrant's gRPC port, which QdrantClient uses (6333 is the REST port).
        public int QdrantPort { get; set; } = 6334;
        public string QdrantCollection { get; set; } = "CollectionName";
    }
}

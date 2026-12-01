using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using RAG.Application.Interfaces;
using RAG.Domain;

namespace RAG.Infrastructure.Service
{
    public class EmbeddingService(HttpClient httpClient, IOptions<RagConfig> _config) : IEmbeddingService
    {
        private const int BatchSize = 32;
        private readonly RagConfig config = _config.Value;

        public async Task<List<float[]>> EmbedDocumentsAsync(IReadOnlyList<string> texts)
        {
            var all = new List<float[]>();
            foreach (var batch in texts.Chunk(BatchSize))
                all.AddRange(await EmbedAsync(batch.Select(t => config.DocumentPrefix + t)));
            return all;
        }
        public async Task<float[]> EmbedQueryAsync(string query) =>
        (await EmbedAsync([config.QueryPrefix + query]))[0];
        private async Task<List<float[]>> EmbedAsync(IEnumerable<string> inputs)
        {
            var body = new JsonObject
            {
                ["model"] = config.EmbedModel,
                ["input"] = new JsonArray(inputs.Select(i => (JsonNode)i!).ToArray()),
            };
            
            using var response = await httpClient.PostAsJsonAsync(config.OllamaUrl + "/api/embed", body);
            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadFromJsonAsync<JsonObject>() ?? throw new InvalidOperationException("Failed to parse JSON response from embedding service.");
            return [.. json["embeddings"]!.AsArray().Select(e => Normalize(e!.AsArray().Select(v => v!.GetValue<float>()).ToArray()))];
        }

        private static float[] Normalize(float[] v)
        {
            var norm = MathF.Sqrt(v.Sum(x => x * x));
            return norm == 0 ? v : v.Select(x => x / norm).ToArray();
        }
    }
    
}
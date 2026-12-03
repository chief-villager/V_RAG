using Microsoft.Extensions.Options;
using RAG.Domain;

namespace RAG.Infrastructure.Service
{
    /// <summary>
    /// Loads the embedding model and the chat model into Ollama's memory when the app
    /// starts, so the first real request doesn't pay the model-loading time.
    /// Runs as a hosted service: the host starts it after the app is built, in the
    /// background, so startup isn't blocked and a failure is logged instead of crashing the app.
    /// </summary>
    public class OllamaWarmUp(
        IHttpClientFactory httpClientFactory,
        IOptions<RagConfig> options,
        ILogger<OllamaWarmUp> logger) : BackgroundService
    {
        private readonly RagConfig config = options.Value;

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            var http = httpClientFactory.CreateClient();
            http.BaseAddress = new Uri(config.OllamaUrl);

            try
            {
                // Load the embedding model and keep it in memory (keep_alive -1 = never unload).
                using var embed = await http.PostAsJsonAsync("/api/embed", new
                {
                    model = config.EmbedModel,
                    input = "warm up",
                    keep_alive = -1
                }, stoppingToken);
                embed.EnsureSuccessStatusCode();

                // Load the chat model, generating just 1 token.
                using var generate = await http.PostAsJsonAsync("/api/generate", new
                {
                    model = config.LlmModel,
                    prompt = "hi",
                    stream = false,
                    keep_alive = -1,
                    options = new { num_predict = 1 }
                }, stoppingToken);
                generate.EnsureSuccessStatusCode();

                logger.LogInformation("Ollama models warmed up: {EmbedModel}, {LlmModel}",
                    config.EmbedModel, config.LlmModel);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // App is shutting down; nothing to do.
            }
            catch (Exception ex)
            {
                // Warm-up is an optimisation: if Ollama isn't up yet, the first request
                // just loads the models itself.
                logger.LogWarning(ex, "Ollama warm-up failed; models will load on first use");
            }
        }
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using OllamaSharp;
using Qdrant.Client;
using RAG.Application.Interfaces;
using RAG.Application.Services;
using RAG.Domain;
using RAG.Host.Endpoints;
using RAG.Infrastructure.Persistence;
using RAG.Infrastructure.Service;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();
// Unhandled exceptions are returned as ProblemDetails too, matching the shape
// ToHttpResult uses for failed Results.
builder.Services.AddProblemDetails();
var dbconnection = builder.Configuration.GetConnectionString("Default");

builder.Services.AddOptions<RagConfig>().Bind(builder.Configuration.GetSection("RagConfig"))
    .ValidateDataAnnotations()
    .ValidateOnStart();

builder.Services.AddDbContext<AppDbContext>( options =>
{
    options.UseSqlServer(dbconnection);
});

// Application services
builder.Services.AddSingleton<IDocumentLoader, DocumentLoader>();
builder.Services.AddSingleton<IRecursiveSplitterService, RecursiveSplitterService>();
builder.Services.AddHttpClient<IEmbeddingService, EmbeddingService>();

// Ollama chat client and Qdrant client are thread-safe and meant to be long-lived,
// so one instance each for the whole app (AddChatClient defaults to singleton).
builder.Services.AddChatClient(sp =>
{
    var cfg = sp.GetRequiredService<IOptions<RagConfig>>().Value;
    return new OllamaApiClient(new Uri(cfg.OllamaUrl), cfg.LlmModel);
});
builder.Services.AddSingleton(sp =>
{
    var cfg = sp.GetRequiredService<IOptions<RagConfig>>().Value;
    return new QdrantClient(cfg.QdrantHost, cfg.QdrantPort);
});
builder.Services.AddSingleton<IVectorStore, QdrantVectorStore>();

// Scoped because it uses AppDbContext (one per request).
builder.Services.AddScoped<RAGService>();

// Preloads the Ollama models in the background once the app has started.
// (Never call builder.Services.BuildServiceProvider() to get a service here: that
// builds a second container with its own copies of every singleton — warning ASP0000.)
builder.Services.AddHttpClient();
builder.Services.AddHostedService<OllamaWarmUp>();

var app = builder.Build();


// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.UseExceptionHandler();
app.UseHttpsRedirection();

app.MapRagEndpoints();

app.Run();


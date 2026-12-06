using RAG.Application.Dto;
using RAG.Application.Services;
using RAG.Domain;
using RAG.Host.Contracts;
using RAG.Host.Extensions;

namespace RAG.Host.Endpoints
{
    public static class RagEndpoints
    {
        public static IEndpointRouteBuilder MapRagEndpoints(this IEndpointRouteBuilder app)
        {
            var group = app.MapGroup("/api").WithTags("RAG");

            group.MapPost("/documents/load", async (LoadDocumentsRequest request, RAGService rag, CancellationToken ct) =>
                    (await rag.LoadDocumentAsync(request.DirectoryPath, ct)).ToHttpResult())
                .WithName("LoadDocuments")
                .WithSummary("Load every .txt, .md and .pdf file in a server folder into the vector store")
                .Produces<SuccessResponse<LoadDocumentsSummary>>()
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

            group.MapPost("/ask", async (AskRequest request, RAGService rag, CancellationToken ct) =>
                    (await rag.AskAsync(request.Question, ct)).ToHttpResult())
                .WithName("Ask")
                .WithSummary("Answer a question from the loaded documents, with the sources it used")
                .Produces<SuccessResponse<AskResponseDto>>()
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

            group.MapDelete("/documents/{documentId:guid}", async (Guid documentId, RAGService rag, CancellationToken ct) =>
                    (await rag.DeleteAsync(documentId, ct)).ToHttpResult())
                .WithName("DeleteDocument")
                .WithSummary("Delete a document's record and all of its stored chunks")
                .Produces<SuccessResponse>()
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

            return app;
        }
    }
}

using RAG.Domain.Utility;
using RAG.Host.Contracts;

namespace RAG.Host.Extensions
{
    /// <summary>
    /// Turns a service <see cref="Result"/> into an HTTP response, so every endpoint
    /// answers in the same shape:
    /// success → <c>{ "message": ..., "data": ... }</c> with the result's status;
    /// failure → a ProblemDetails body (<c>{ "status", "title", "detail" }</c>) with the result's status.
    /// </summary>
    public static class ResultExtensions
    {
        public static IResult ToHttpResult(this Result result) =>
            result.IsSuccess
                ? Results.Json(new SuccessResponse(result.Message), statusCode: (int)result.Status)
                : ToProblem(result);

        // Picked over the overload above for Result<T>, so the value is included as "data".
        public static IResult ToHttpResult<T>(this Result<T> result) =>
            result.IsSuccess
                ? Results.Json(new SuccessResponse<T>(result.Message, result.Value), statusCode: (int)result.Status)
                : ToProblem(result);

        private static IResult ToProblem(Result result) =>
            Results.Problem(detail: result.Error, statusCode: (int)result.Status);
    }
}

namespace RAG.Host.Contracts
{
    /// <summary>Body of a successful response with nothing to return but a message.</summary>
    public record SuccessResponse(string Message);

    /// <summary>Body of a successful response that returns a value.</summary>
    public record SuccessResponse<T>(string Message, T? Data);
}

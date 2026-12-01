using System.Net;

namespace RAG.Domain.Utility
{
    /// <summary>
    /// The outcome of an operation that can fail in an expected way (bad input, not found,
    /// a service being down). Unexpected errors should still be thrown as exceptions.
    /// </summary>
    public class Result
    {
        public bool IsSuccess { get; }

        // Derived, so success and failure can never disagree.
        public bool IsFailure => !IsSuccess;

        /// <summary>Set on success; empty on failure.</summary>
        public string Message { get; }

        /// <summary>Set on failure; null on success.</summary>
        public string? Error { get; }

        /// <summary>The HTTP status an endpoint should respond with.</summary>
        public HttpStatusCode Status { get; }

        protected Result(bool isSuccess, string message, string? error, HttpStatusCode status)
        {
            IsSuccess = isSuccess;
            Message = message;
            Error = error;
            Status = status;
        }

        public static Result Success(string message, HttpStatusCode status = HttpStatusCode.OK) =>
            new(true, message, null, status);

        public static Result Failure(string error, HttpStatusCode status) =>
            new(false, string.Empty, error, status);

        public static Result<T> Success<T>(T value, string message, HttpStatusCode status = HttpStatusCode.OK) =>
            new(true, value, message, null, status);

        public static Result<T> Failure<T>(string error, HttpStatusCode status) =>
            new(false, default, string.Empty, error, status);
    }

    /// <summary>A <see cref="Result"/> that carries a typed value on success.</summary>
    public class Result<T> : Result
    {
        /// <summary>The value on success; default (usually null) on failure.</summary>
        public T? Value { get; }

        internal Result(bool isSuccess, T? value, string message, string? error, HttpStatusCode status)
            : base(isSuccess, message, error, status)
        {
            Value = value;
        }
    }
}

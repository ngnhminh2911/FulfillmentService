namespace Fulfillment.Application.Common.Results;

using System;
using System.Collections.Generic;

public sealed record Error(
    string Code,
    string Message,
    int StatusCode = 400,
    IReadOnlyDictionary<string, object?>? Extensions = null)
{
    public static readonly Error None = new(string.Empty, string.Empty, 200);

    public static Error Validation(string code, string message, IReadOnlyDictionary<string, object?>? extensions = null)
        => new(code, message, 400, extensions);
    public static Error Forbidden(string code, string message) => new(code, message, 403);
    public static Error NotFound(string code, string message) => new(code, message, 404);
    public static Error Conflict(string code, string message, IReadOnlyDictionary<string, object?>? extensions = null)
        => new(code, message, 409, extensions);
    public static Error Unavailable(string code, string message) => new(code, message, 503);
}

public class Result
{
    protected Result(bool isSuccess, Error error)
    {
        if (isSuccess && error != Error.None)
            throw new InvalidOperationException("A successful result cannot carry an error.");
        if (!isSuccess && error == Error.None)
            throw new InvalidOperationException("A failure result must carry an error.");

        IsSuccess = isSuccess;
        Error = error;
    }

    public bool IsSuccess { get; }
    public bool IsFailure => !IsSuccess;
    public Error Error { get; }

    public static Result Success() => new(true, Error.None);
    public static Result Failure(Error error) => new(false, error);

    public static Result<T> Success<T>(T value) => new(value, true, Error.None);
    public static Result<T> Failure<T>(Error error) => new(default, false, error);

    /// <summary>
    /// Produces a <see cref="Result{TOut}"/> using <paramref name="mapper"/> when successful, or propagates the existing <see cref="Error"/>.
    /// </summary>
    public Result<TOut> Map<TOut>(Func<TOut> mapper)
        => IsSuccess ? Success(mapper()) : Failure<TOut>(Error);
}

public sealed class Result<T> : Result
{
    private readonly T? _value;

    internal Result(T? value, bool isSuccess, Error error)
        : base(isSuccess, error)
    {
        _value = value;
    }

    public T Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException($"Cannot access Value on a failed Result ({Error.Code}: {Error.Message}).");

    /// <summary>
    /// Transforms the inner value to <typeparamref name="TOut"/> when successful, or propagates the existing <see cref="Error"/>.
    /// </summary>
    public Result<TOut> Map<TOut>(Func<T, TOut> mapper)
        => IsSuccess ? Success(mapper(Value)) : Failure<TOut>(Error);

        public static implicit operator Result<T>(T value) => Success(value);
        public static implicit operator Result<T>(Error error) => Failure<T>(error);
}

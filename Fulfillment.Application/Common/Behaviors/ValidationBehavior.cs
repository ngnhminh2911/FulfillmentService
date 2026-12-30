namespace Fulfillment.Application.Common.Behaviors;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using FluentValidation;
using Fulfillment.Application.Common.Results;
using MediatR;

/// <summary>
/// MediatR pipeline behavior that automatically runs all registered FluentValidation validators
/// for any request before executing its handler.
/// Returns a failed <see cref="Result"/> / <see cref="Result{T}"/> when applicable instead of throwing.
/// </summary>
public sealed class ValidationBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    private readonly IEnumerable<IValidator<TRequest>> _validators;

    public ValidationBehavior(IEnumerable<IValidator<TRequest>> validators)
    {
        _validators = validators;
    }

    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        if (!_validators.Any())
            return await next();

        var context = new ValidationContext<TRequest>(request);
        var results = await Task.WhenAll(
            _validators.Select(v => v.ValidateAsync(context, cancellationToken)));

        var failures = results
            .SelectMany(r => r.Errors)
            .Where(f => f is not null)
            .ToList();

        if (failures.Count == 0)
            return await next();

        var primary = failures[0];
        var firstCustomCode = failures
            .Select(f => f.ErrorCode)
            .FirstOrDefault(c => !string.IsNullOrWhiteSpace(c) && !c.EndsWith("Validator", StringComparison.Ordinal));
        var errorCode = firstCustomCode ?? "VAL_INVALID_INPUT";
        var fieldErrors = failures
            .GroupBy(f => string.IsNullOrWhiteSpace(f.PropertyName) ? "request" : f.PropertyName)
            .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).Distinct().ToArray());
        var detail = string.Join(" ", failures.Select(f => f.ErrorMessage).Distinct());

        var extensions = new Dictionary<string, object?> { ["errors"] = fieldErrors };
        var error = Error.Validation(errorCode, detail, extensions);

        if (typeof(TResponse) == typeof(Result))
            return (TResponse)(object)Result.Failure(error);

        if (typeof(TResponse).IsGenericType && typeof(TResponse).GetGenericTypeDefinition() == typeof(Result<>))
        {
            var innerType = typeof(TResponse).GetGenericArguments()[0];
            var failureMethod = typeof(Result)
                .GetMethods(BindingFlags.Public | BindingFlags.Static)
                .First(m => m.Name == nameof(Result.Failure) && m.IsGenericMethodDefinition)
                .MakeGenericMethod(innerType);

            return (TResponse)failureMethod.Invoke(null, new object[] { error })!;
        }

        throw new ValidationException(failures);
    }
}

namespace Fulfillment.Application.Common.Extensions;

using System;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Interfaces;
using Fulfillment.Domain.Base;

public static class DbContextExtensions
{
    /// <summary>
    /// Queries an entity by primary key on <see cref="IFulfillmentDbContext"/> and returns <paramref name="error"/> if missing.
    /// </summary>
    public static Task<Result<T>> FindOrFailureAsync<T>(
        this IFulfillmentDbContext db,
        Guid id,
        Error error,
        bool asNoTracking = false,
        CancellationToken cancellationToken = default)
        where T : BaseEntity<Guid>
        => db.FindOrFailureAsync<T>(x => x.Id == id, error, asNoTracking, cancellationToken);

    /// <summary>
    /// Queries an entity by primary key on <see cref="IFulfillmentDbContext"/> and returns a 404 <see cref="Result{T}"/> failure if missing.
    /// </summary>
    public static Task<Result<T>> FindOrFailureAsync<T>(
        this IFulfillmentDbContext db,
        Guid id,
        string errorCode,
        string? notFoundMessage = null,
        bool asNoTracking = false,
        CancellationToken cancellationToken = default)
        where T : BaseEntity<Guid>
        => db.FindOrFailureAsync<T>(
            id,
            Error.NotFound(errorCode, notFoundMessage ?? $"{typeof(T).Name} with ID '{id}' was not found."),
            asNoTracking,
            cancellationToken);

    /// <summary>
    /// Queries the first entity matching <paramref name="predicate"/> on <see cref="IFulfillmentDbContext"/> and returns <paramref name="error"/> if missing.
    /// </summary>
    public static async Task<Result<T>> FindOrFailureAsync<T>(
        this IFulfillmentDbContext db,
        Expression<Func<T, bool>> predicate,
        Error error,
        bool asNoTracking = false,
        CancellationToken cancellationToken = default)
        where T : class
    {
        var query = asNoTracking ? db.Set<T>().AsNoTracking() : db.Set<T>();
        var entity = await query.FirstOrDefaultAsync(predicate, cancellationToken);
        return entity is null ? Result.Failure<T>(error) : Result.Success(entity);
    }

    /// <summary>
    /// Ensures no entity matches <paramref name="predicate"/>; otherwise returns a failure <see cref="Result"/>.
    /// </summary>
    public static async Task<Result> EnsureNotExistsAsync<T>(
        this IFulfillmentDbContext db,
        Expression<Func<T, bool>> predicate,
        Error error,
        CancellationToken cancellationToken = default)
        where T : class
    {
        var exists = await db.Set<T>().AsNoTracking().AnyAsync(predicate, cancellationToken);
        return exists ? Result.Failure(error) : Result.Success();
    }

    /// <summary>
    /// Ensures at least one entity matches <paramref name="predicate"/>; otherwise returns a failure <see cref="Result"/>.
    /// </summary>
    public static async Task<Result> EnsureExistsAsync<T>(
        this IFulfillmentDbContext db,
        Expression<Func<T, bool>> predicate,
        Error error,
        CancellationToken cancellationToken = default)
        where T : class
    {
        var exists = await db.Set<T>().AsNoTracking().AnyAsync(predicate, cancellationToken);
        return exists ? Result.Success() : Result.Failure(error);
    }
}

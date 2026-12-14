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
    /// Queries an entity by primary key on <see cref="IFulfillmentDbContext"/> and returns a 404 <see cref="Result{T}"/> failure if missing.
    /// </summary>
    public static async Task<Result<T>> FindOrFailureAsync<T>(
        this IFulfillmentDbContext db,
        Guid id,
        string errorCode,
        string? notFoundMessage = null,
        CancellationToken cancellationToken = default)
        where T : BaseEntity<Guid>
    {
        var entity = await db.Set<T>().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (entity is null)
        {
            return Error.NotFound(errorCode, notFoundMessage ?? $"{typeof(T).Name} with ID '{id}' was not found.");
        }

        return Result.Success(entity);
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

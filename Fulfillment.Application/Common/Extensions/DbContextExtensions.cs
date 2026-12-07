namespace Fulfillment.Application.Common.Extensions;

using System;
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
    /// Resolves the <see cref="DbSet{T}"/> from <see cref="IFulfillmentDbContext"/>.
    /// </summary>
    public static DbSet<T> Set<T>(this IFulfillmentDbContext db) where T : class
    {
        if (db is DbContext efContext)
        {
            return efContext.Set<T>();
        }

        throw new NotSupportedException($"The context '{db.GetType().Name}' does not expose a generic DbSet<{typeof(T).Name}>.");
    }
}

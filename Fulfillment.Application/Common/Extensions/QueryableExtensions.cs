namespace Fulfillment.Application.Common.Extensions;

using System;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Fulfillment.Application.Common.Models;

public static class QueryableExtensions
{
    /// <summary>
    /// Normalizes pagination parameters, counts total items (unless <paramref name="totalCount"/> is provided),
    /// short-circuits when the requested page is out of range, and projects results to <typeparamref name="TDto"/>.
    /// </summary>
    public static async Task<PagedData<TDto>> ToPagedDataAsync<T, TDto>(
        this IQueryable<T> query,
        int page,
        int pageSize,
        Expression<Func<T, TDto>> selector,
        int? totalCount = null,
        CancellationToken cancellationToken = default)
    {
        var (safePage, safePageSize) = PaginationConstants.Normalize(page, pageSize);
        var count = totalCount ?? await query.CountAsync(cancellationToken);
        var metadata = PaginationMetadata.Create(safePage, safePageSize, count);

        if (count == 0 || (long)(safePage - 1) * safePageSize >= count)
            return new PagedData<TDto>(Array.Empty<TDto>(), metadata);

        var items = await query
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .Select(selector)
            .ToListAsync(cancellationToken);

        return new PagedData<TDto>(items, metadata);
    }
}

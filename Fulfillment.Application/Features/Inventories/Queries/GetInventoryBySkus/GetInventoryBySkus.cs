namespace Fulfillment.Application.Features.Inventories.Queries.GetInventoryBySkus;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Interfaces;
using Fulfillment.Application.Contracts.Inventory;
using MediatR;
using Microsoft.EntityFrameworkCore;

public sealed record GetInventoryBySkusQuery(IReadOnlyList<Guid> SkuIds) : IRequest<Result<IReadOnlyList<InventoryItemResponse>>>;

public sealed class GetInventoryBySkusQueryHandler(IFulfillmentDbContext dbContext)
    : IRequestHandler<GetInventoryBySkusQuery, Result<IReadOnlyList<InventoryItemResponse>>>
{
    public async Task<Result<IReadOnlyList<InventoryItemResponse>>> Handle(GetInventoryBySkusQuery query, CancellationToken cancellationToken)
    {
        if (query.SkuIds == null || query.SkuIds.Count == 0)
            return Result.Success<IReadOnlyList<InventoryItemResponse>>(Array.Empty<InventoryItemResponse>());

        var distinctSkuIds = query.SkuIds.Distinct().ToList();
        var items = await dbContext.InventoryItems
            .AsNoTracking()
            .Where(i => distinctSkuIds.Contains(i.SkuId))
            .ToListAsync(cancellationToken);

        return items.Select(InventoryMapper.ToResponse).ToList();
    }
}

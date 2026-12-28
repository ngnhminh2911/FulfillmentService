namespace Fulfillment.Application.Features.Inventories.Queries.GetLowStockAlerts;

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

public sealed record GetLowStockAlertsQuery(
    Guid? WarehouseId,
    Guid CurrentUserId,
    bool IsAdmin) : IRequest<Result<IReadOnlyList<LowStockAlertItemResponse>>>;

public sealed class GetLowStockAlertsQueryHandler(IFulfillmentDbContext dbContext)
    : IRequestHandler<GetLowStockAlertsQuery, Result<IReadOnlyList<LowStockAlertItemResponse>>>
{
    public async Task<Result<IReadOnlyList<LowStockAlertItemResponse>>> Handle(GetLowStockAlertsQuery query, CancellationToken cancellationToken)
    {
        var warehouseResult = await InventoryHelpers.ResolveEffectiveWarehouseIdAsync(
            dbContext, query.WarehouseId, query.CurrentUserId, query.IsAdmin, cancellationToken);
        if (warehouseResult.IsFailure)
            return warehouseResult.Error;

        return await dbContext.InventoryItems
            .AsNoTracking()
            .Where(i => i.WarehouseId == warehouseResult.Value &&
                        i.IsLowStockAlertEnabled &&
                        (i.AvailableQuantity ?? i.TotalQuantity) <= i.MinStockThreshold)
            .OrderBy(i => i.AvailableQuantity ?? i.TotalQuantity)
            .Select(i => new LowStockAlertItemResponse(
                i.SkuId,
                i.WarehouseId,
                i.AvailableQuantity ?? i.TotalQuantity,
                i.TotalQuantity,
                i.ReservedQuantity,
                i.MinStockThreshold,
                i.LastMovementAt))
            .ToListAsync(cancellationToken);
    }
}

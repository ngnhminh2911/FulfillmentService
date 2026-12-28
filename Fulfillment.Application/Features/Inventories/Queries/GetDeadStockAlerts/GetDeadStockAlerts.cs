namespace Fulfillment.Application.Features.Inventories.Queries.GetDeadStockAlerts;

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

public sealed record GetDeadStockAlertsQuery(
    Guid? WarehouseId,
    int Days,
    Guid CurrentUserId,
    bool IsAdmin) : IRequest<Result<IReadOnlyList<DeadStockAlertItemResponse>>>;

public sealed class GetDeadStockAlertsQueryHandler(IFulfillmentDbContext dbContext)
    : IRequestHandler<GetDeadStockAlertsQuery, Result<IReadOnlyList<DeadStockAlertItemResponse>>>
{
    public async Task<Result<IReadOnlyList<DeadStockAlertItemResponse>>> Handle(GetDeadStockAlertsQuery query, CancellationToken cancellationToken)
    {
        var warehouseResult = await InventoryHelpers.ResolveEffectiveWarehouseIdAsync(
            dbContext, query.WarehouseId, query.CurrentUserId, query.IsAdmin, cancellationToken);
        if (warehouseResult.IsFailure)
            return warehouseResult.Error;

        var effectiveDays = query.Days > 0 ? query.Days : 30;
        var cutoffDate = DateTimeOffset.UtcNow.AddDays(-effectiveDays);

        return await dbContext.InventoryItems
            .AsNoTracking()
            .Where(i => i.WarehouseId == warehouseResult.Value &&
                        (i.AvailableQuantity ?? i.TotalQuantity) > 0 &&
                        i.LastMovementAt <= cutoffDate)
            .OrderBy(i => i.LastMovementAt)
            .Select(i => new DeadStockAlertItemResponse(
                i.SkuId,
                i.WarehouseId,
                i.AvailableQuantity ?? i.TotalQuantity,
                i.TotalQuantity,
                i.LastMovementAt,
                (int)(DateTimeOffset.UtcNow - i.LastMovementAt).TotalDays))
            .ToListAsync(cancellationToken);
    }
}

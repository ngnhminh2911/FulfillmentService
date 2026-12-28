namespace Fulfillment.Application.Features.Inventories.Queries.GetLowStockAlerts;

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Services.Inventory;
using MediatR;

public sealed record GetLowStockAlertsQuery(
    Guid? WarehouseId,
    Guid CurrentUserId,
    bool IsAdmin) : IRequest<Result<IReadOnlyList<LowStockAlertItemResponse>>>;

public sealed class GetLowStockAlertsQueryHandler(IInventoryQueryService queryService)
    : IRequestHandler<GetLowStockAlertsQuery, Result<IReadOnlyList<LowStockAlertItemResponse>>>
{
    public Task<Result<IReadOnlyList<LowStockAlertItemResponse>>> Handle(GetLowStockAlertsQuery query, CancellationToken cancellationToken)
        => queryService.GetLowStockAlertsAsync(query.WarehouseId, query.CurrentUserId, query.IsAdmin, cancellationToken);
}

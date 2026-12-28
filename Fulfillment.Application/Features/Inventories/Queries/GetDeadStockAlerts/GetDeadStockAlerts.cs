namespace Fulfillment.Application.Features.Inventories.Queries.GetDeadStockAlerts;

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Services.Inventory;
using MediatR;

public sealed record GetDeadStockAlertsQuery(
    Guid? WarehouseId,
    int Days,
    Guid CurrentUserId,
    bool IsAdmin) : IRequest<Result<IReadOnlyList<DeadStockAlertItemResponse>>>;

public sealed class GetDeadStockAlertsQueryHandler(IInventoryQueryService queryService)
    : IRequestHandler<GetDeadStockAlertsQuery, Result<IReadOnlyList<DeadStockAlertItemResponse>>>
{
    public Task<Result<IReadOnlyList<DeadStockAlertItemResponse>>> Handle(GetDeadStockAlertsQuery query, CancellationToken cancellationToken)
        => queryService.GetDeadStockAlertsAsync(query.WarehouseId, query.Days, query.CurrentUserId, query.IsAdmin, cancellationToken);
}

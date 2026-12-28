namespace Fulfillment.Application.Features.Inventories.Queries.GetInventoryLedgers;

using System;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Services.Inventory;
using MediatR;

public sealed record GetInventoryLedgersQuery(
    InventoryLedgerFilterRequest Request,
    Guid CurrentUserId,
    bool IsAdmin) : IRequest<Result<InventoryLedgerPagedResponse>>;

public sealed class GetInventoryLedgersQueryHandler(IInventoryQueryService queryService)
    : IRequestHandler<GetInventoryLedgersQuery, Result<InventoryLedgerPagedResponse>>
{
    public Task<Result<InventoryLedgerPagedResponse>> Handle(GetInventoryLedgersQuery query, CancellationToken cancellationToken)
        => queryService.GetLedgersAsync(query.Request, query.CurrentUserId, query.IsAdmin, cancellationToken);
}

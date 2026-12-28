namespace Fulfillment.Application.Features.Inventories.Queries.GetInventoryBySkuId;

using System;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Services.Inventory;
using MediatR;

public sealed record GetInventoryBySkuIdQuery(Guid SkuId) : IRequest<Result<InventoryItemResponse>>;

public sealed class GetInventoryBySkuIdQueryHandler(IInventoryQueryService queryService)
    : IRequestHandler<GetInventoryBySkuIdQuery, Result<InventoryItemResponse>>
{
    public Task<Result<InventoryItemResponse>> Handle(GetInventoryBySkuIdQuery query, CancellationToken cancellationToken)
        => queryService.GetBySkuIdAsync(query.SkuId, cancellationToken);
}

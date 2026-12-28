namespace Fulfillment.Application.Features.Inventories.Queries.GetInventoryBySkus;

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Services.Inventory;
using MediatR;

public sealed record GetInventoryBySkusQuery(IReadOnlyList<Guid> SkuIds) : IRequest<Result<IReadOnlyList<InventoryItemResponse>>>;

public sealed class GetInventoryBySkusQueryHandler(IInventoryQueryService queryService)
    : IRequestHandler<GetInventoryBySkusQuery, Result<IReadOnlyList<InventoryItemResponse>>>
{
    public Task<Result<IReadOnlyList<InventoryItemResponse>>> Handle(GetInventoryBySkusQuery query, CancellationToken cancellationToken)
        => queryService.GetByListSkuAsync(query.SkuIds, cancellationToken);
}

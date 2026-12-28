namespace Fulfillment.Application.Features.Inventories.Queries.GetInventoryBySkuId;

using System;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Extensions;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Interfaces;
using Fulfillment.Application.Contracts.Inventory;
using Fulfillment.Domain.Entities;
using MediatR;

public sealed record GetInventoryBySkuIdQuery(Guid SkuId) : IRequest<Result<InventoryItemResponse>>;

public sealed class GetInventoryBySkuIdQueryHandler(IFulfillmentDbContext dbContext)
    : IRequestHandler<GetInventoryBySkuIdQuery, Result<InventoryItemResponse>>
{
    public async Task<Result<InventoryItemResponse>> Handle(GetInventoryBySkuIdQuery query, CancellationToken cancellationToken)
    {
        var itemResult = await dbContext.FindOrFailureAsync<InventoryItem>(
            i => i.SkuId == query.SkuId,
            Error.NotFound("INVENTORY_NOT_FOUND", $"Inventory not found for SKU '{query.SkuId}'."),
            asNoTracking: true,
            cancellationToken);

        return itemResult.Map(InventoryMapper.ToResponse);
    }
}

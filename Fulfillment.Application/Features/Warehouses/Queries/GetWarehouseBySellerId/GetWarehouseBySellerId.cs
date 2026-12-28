namespace Fulfillment.Application.Features.Warehouses.Queries.GetWarehouseBySellerId;

using System;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Extensions;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Contracts.Warehouse;
using Fulfillment.Application.Interfaces;
using Fulfillment.Domain.Entities;
using MediatR;

public sealed record GetWarehouseBySellerIdQuery(Guid SellerId) : IRequest<Result<WarehouseDto>>;

public sealed class GetWarehouseBySellerIdQueryHandler(IFulfillmentDbContext dbContext)
    : IRequestHandler<GetWarehouseBySellerIdQuery, Result<WarehouseDto>>
{
    public async Task<Result<WarehouseDto>> Handle(GetWarehouseBySellerIdQuery query, CancellationToken cancellationToken)
    {
        var warehouseResult = await dbContext.FindOrFailureAsync<Warehouse>(
            w => w.SellerId == query.SellerId && w.IsActive,
            Error.NotFound("WAREHOUSE_NOT_FOUND", $"No active warehouse found for seller '{query.SellerId}'."),
            asNoTracking: true,
            cancellationToken);

        return warehouseResult.Map(WarehouseMapper.ToDto);
    }
}

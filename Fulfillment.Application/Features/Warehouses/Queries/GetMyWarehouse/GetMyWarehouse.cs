namespace Fulfillment.Application.Features.Warehouses.Queries.GetMyWarehouse;

using System;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Extensions;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Contracts.Warehouse;
using Fulfillment.Application.Interfaces;
using Fulfillment.Domain.Entities;
using MediatR;

public sealed record GetMyWarehouseQuery(
    Guid UserId,
    bool ProvisionOnRead,
    string? ShopName = null,
    string? Address = null) : IRequest<Result<WarehouseDto>>;

public sealed class GetMyWarehouseQueryHandler(IFulfillmentDbContext dbContext)
    : IRequestHandler<GetMyWarehouseQuery, Result<WarehouseDto>>
{
    public async Task<Result<WarehouseDto>> Handle(GetMyWarehouseQuery query, CancellationToken cancellationToken)
    {
        var warehouseResult = await dbContext.FindOrFailureAsync<Warehouse>(
            w => w.SellerId == query.UserId && w.IsActive,
            Error.NotFound(
                "WAREHOUSE_NOT_FOUND",
                "No active warehouse found for this seller. A warehouse with a complete province, district, and ward address must be created first."),
            asNoTracking: true,
            cancellationToken);

        return warehouseResult.Map(WarehouseMapper.ToDto);
    }
}

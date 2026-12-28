namespace Fulfillment.Application.Features.Warehouses.Commands.UpdateWarehouseBySellerId;

using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Interfaces;
using Fulfillment.Application.Interfaces.Shipping;
using Fulfillment.Application.Contracts.Warehouse;
using MediatR;
using Microsoft.EntityFrameworkCore;

public sealed class UpdateWarehouseBySellerIdCommandHandler(
    IFulfillmentDbContext dbContext,
    IShippingLocationService locations)
    : IRequestHandler<UpdateWarehouseBySellerIdCommand, Result<WarehouseDto>>
{
    public async Task<Result<WarehouseDto>> Handle(UpdateWarehouseBySellerIdCommand command, CancellationToken cancellationToken)
    {
        var warehouse = await dbContext.Warehouses
            .FirstOrDefaultAsync(w => w.SellerId == command.SellerId && w.IsActive, cancellationToken);

        if (warehouse is null)
            return Error.NotFound("WAREHOUSE_NOT_FOUND", $"No active warehouse found for seller '{command.SellerId}'.");

        var request = command.Request;
        var patch = new WarehousePatch(
            request.ShopName,
            request.PickupAddress,
            request.ContactPhone,
            request.ProvinceId,
            request.DistrictId,
            request.WardCode,
            request.ProvinceName,
            GhnShopId: null);

        var applyResult = await WarehouseLocationHelper.ApplyUpdateToEntityAsync(
            locations,
            warehouse,
            patch,
            checkOnlyIfAddressProvided: false,
            cancellationToken);
        if (applyResult.IsFailure)
            return applyResult.Error;

        await dbContext.SaveChangesAsync(cancellationToken);
        return WarehouseMapper.ToDto(warehouse);
    }
}

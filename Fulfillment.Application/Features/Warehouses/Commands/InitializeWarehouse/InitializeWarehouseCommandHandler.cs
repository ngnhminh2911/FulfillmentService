namespace Fulfillment.Application.Features.Warehouses.Commands.InitializeWarehouse;

using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Interfaces;
using Fulfillment.Application.Interfaces.Shipping;
using Fulfillment.Application.Contracts.Warehouse;
using MediatR;
using Microsoft.EntityFrameworkCore;

public sealed class InitializeWarehouseCommandHandler(
    IFulfillmentDbContext dbContext,
    IShippingLocationService locations)
    : IRequestHandler<InitializeWarehouseCommand, Result<InternalWarehouseResponse>>
{
    public async Task<Result<InternalWarehouseResponse>> Handle(InitializeWarehouseCommand command, CancellationToken cancellationToken)
    {
        var request = command.Request;
        var effectiveSellerId = request.EffectiveSellerId;

        var existingWarehouse = await dbContext.Warehouses
            .FirstOrDefaultAsync(w => w.IsActive && w.SellerId == effectiveSellerId, cancellationToken);

        if (existingWarehouse != null)
        {
            return new InternalWarehouseResponse(
                existingWarehouse.Id,
                effectiveSellerId,
                "ACTIVE",
                existingWarehouse.CreatedAt);
        }

        var verifiedResult = await WarehouseLocationHelper.EnsureVerifiedAddressAsync(
            locations,
            request.ProvinceId,
            request.DistrictId,
            request.WardCode,
            cancellationToken);
        if (verifiedResult.IsFailure)
            return verifiedResult.Error;

        var generatedCode = await WarehouseLocationHelper.GenerateUniqueCodeAsync(dbContext, effectiveSellerId, cancellationToken);
        var warehouse = WarehouseMapper.ToEntity(
            generatedCode,
            effectiveSellerId,
            new WarehousePatch(
                request.ShopName,
                request.PickupAddress,
                request.ContactPhone,
                request.ProvinceId,
                request.DistrictId,
                request.WardCode,
                request.ProvinceName,
                GhnShopId: null),
            request.ProvinceId,
            request.DistrictId,
            request.WardCode,
            verifiedResult.Value.ProvinceName);

        dbContext.Warehouses.Add(warehouse);
        await dbContext.SaveChangesAsync(cancellationToken);

        return new InternalWarehouseResponse(
            warehouse.Id,
            effectiveSellerId,
            "ACTIVE",
            warehouse.CreatedAt);
    }
}

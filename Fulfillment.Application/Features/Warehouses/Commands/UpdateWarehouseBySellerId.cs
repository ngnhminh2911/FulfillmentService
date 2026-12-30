namespace Fulfillment.Application.Features.Warehouses.Commands;

using System;
using System.Threading;
using System.Threading.Tasks;
using FluentValidation;
using Fulfillment.Application.Common.Extensions;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Contracts.Warehouse;
using Fulfillment.Application.Interfaces;
using Fulfillment.Application.Interfaces.Shipping;
using Fulfillment.Domain.Entities;
using MediatR;

public sealed record UpdateWarehouseBySellerIdCommand(
    Guid SellerId,
    InternalUpdateSellerWarehouseRequest Request) : IRequest<Result<WarehouseDto>>;

public sealed class UpdateWarehouseBySellerIdCommandValidator : AbstractValidator<UpdateWarehouseBySellerIdCommand>
{
    public UpdateWarehouseBySellerIdCommandValidator()
    {
        RuleFor(x => x.Request).SetValidator(new InternalUpdateSellerWarehouseRequestValidator());
    }
}

public sealed class UpdateWarehouseBySellerIdCommandHandler(
    IFulfillmentDbContext dbContext,
    IShippingLocationService locations)
    : IRequestHandler<UpdateWarehouseBySellerIdCommand, Result<WarehouseDto>>
{
    public async Task<Result<WarehouseDto>> Handle(UpdateWarehouseBySellerIdCommand command, CancellationToken cancellationToken)
    {
        var warehouseResult = await dbContext.FindOrFailureAsync<Warehouse>(
            w => w.SellerId == command.SellerId && w.IsActive,
            Error.NotFound("WAREHOUSE_NOT_FOUND", $"No active warehouse found for seller '{command.SellerId}'."),
            asNoTracking: false,
            cancellationToken);
        if (warehouseResult.IsFailure)
            return warehouseResult.Error;

        var warehouse = warehouseResult.Value;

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

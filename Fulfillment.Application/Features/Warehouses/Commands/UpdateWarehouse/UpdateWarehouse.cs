namespace Fulfillment.Application.Features.Warehouses.Commands.UpdateWarehouse;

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

public sealed record UpdateWarehouseCommand(
    Guid Id,
    UpdateWarehouseRequest Request,
    Guid CurrentUserId,
    bool IsAdmin) : IRequest<Result<WarehouseDto>>;

public sealed class UpdateWarehouseCommandValidator : AbstractValidator<UpdateWarehouseCommand>
{
    public UpdateWarehouseCommandValidator()
    {
        RuleFor(x => x.Request).SetValidator(new UpdateWarehouseRequestValidator());
    }
}

public sealed class UpdateWarehouseCommandHandler(
    IFulfillmentDbContext dbContext,
    IShippingLocationService locations)
    : IRequestHandler<UpdateWarehouseCommand, Result<WarehouseDto>>
{
    public async Task<Result<WarehouseDto>> Handle(UpdateWarehouseCommand command, CancellationToken cancellationToken)
    {
        var warehouseResult = await dbContext.FindOrFailureAsync<Warehouse>(
            command.Id,
            Error.NotFound("WAREHOUSE_NOT_FOUND", $"Warehouse with ID '{command.Id}' was not found."),
            cancellationToken: cancellationToken);
        if (warehouseResult.IsFailure)
            return warehouseResult.Error;

        var warehouse = warehouseResult.Value;
        var accessResult = warehouse.EnsureAccessibleBy(
            command.CurrentUserId,
            command.IsAdmin,
            "You do not have permission to update this warehouse.");
        if (accessResult.IsFailure)
            return accessResult.Error;

        var request = command.Request;
        var patch = new WarehousePatch(
            request.Name,
            request.Address,
            request.ContactPhone,
            request.ProvinceId,
            request.DistrictId,
            request.WardCode,
            request.ProvinceName,
            request.GhnShopId);

        var applyResult = await WarehouseLocationHelper.ApplyUpdateToEntityAsync(
            locations,
            warehouse,
            patch,
            checkOnlyIfAddressProvided: true,
            cancellationToken);
        if (applyResult.IsFailure)
            return applyResult.Error;

        await dbContext.SaveChangesAsync(cancellationToken);
        return WarehouseMapper.ToDto(warehouse);
    }
}

namespace Fulfillment.Application.Features.Warehouses.Commands.InitializeWarehouse;

using FluentValidation;
using Fulfillment.Application.Contracts.Warehouse;

public sealed class InitializeWarehouseCommandValidator : AbstractValidator<InitializeWarehouseCommand>
{
    public InitializeWarehouseCommandValidator()
    {
        RuleFor(x => x.Request).SetValidator(new InternalCreateWarehouseRequestValidator());
    }
}

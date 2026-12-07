namespace Fulfillment.Application.Services.Warehouse;

using System;
using FluentValidation;

public static class WarehouseValidationRules
{
    public static void ApplyLocationChainRules<T>(
        AbstractValidator<T> validator,
        Func<T, int?> getProvinceId,
        Func<T, int?> getDistrictId,
        Func<T, string?> getWardCode)
    {
        validator.RuleFor(x => getDistrictId(x))
            .Must(d => !d.HasValue || d.Value > 0)
            .WithErrorCode("VAL_INVALID_DISTRICT")
            .WithMessage("DistrictId must be greater than 0.");

        validator.RuleFor(x => x)
            .Must(x =>
            {
                var p = getProvinceId(x);
                var d = getDistrictId(x);
                var w = getWardCode(x)?.Trim();
                var noneGiven = !p.HasValue && !d.HasValue && string.IsNullOrEmpty(w);
                var allGiven = p.HasValue && d.HasValue && !string.IsNullOrEmpty(w);
                return noneGiven || allGiven;
            })
            .WithErrorCode("WAREHOUSE_ADDRESS_INCOMPLETE")
            .WithMessage("The province, district and ward of a warehouse address must be given together.");
    }
}

public sealed class CreateWarehouseRequestValidator : AbstractValidator<CreateWarehouseRequest>
{
    public CreateWarehouseRequestValidator()
    {
        RuleFor(x => x.Code).NotEmpty().WithMessage("Warehouse code is required.");
        RuleFor(x => x.Name).NotEmpty().WithMessage("Warehouse name is required.");

        WarehouseValidationRules.ApplyLocationChainRules(
            this,
            x => x.ProvinceId,
            x => x.DistrictId,
            x => x.WardCode);
    }
}

public sealed class UpdateWarehouseRequestValidator : AbstractValidator<UpdateWarehouseRequest>
{
    public UpdateWarehouseRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Warehouse name is required.");
        RuleFor(x => x.DistrictId)
            .Must(d => !d.HasValue || d.Value > 0)
            .WithErrorCode("VAL_INVALID_DISTRICT")
            .WithMessage("DistrictId must be greater than 0.");
    }
}

public sealed class InternalCreateWarehouseRequestValidator : AbstractValidator<InternalCreateWarehouseRequest>
{
    public InternalCreateWarehouseRequestValidator()
    {
        RuleFor(x => x.SellerId).NotEmpty().WithMessage("Seller ID is required.");
        RuleFor(x => x.ShopName).NotEmpty().WithMessage("Shop name is required.");
        RuleFor(x => x.PickupAddress).NotEmpty().WithMessage("Pickup address is required.");

        WarehouseValidationRules.ApplyLocationChainRules(
            this,
            x => x.ProvinceId,
            x => x.DistrictId,
            x => x.WardCode);
    }
}

public sealed class InternalUpdateSellerWarehouseRequestValidator : AbstractValidator<InternalUpdateSellerWarehouseRequest>
{
    public InternalUpdateSellerWarehouseRequestValidator()
    {
        RuleFor(x => x.DistrictId)
            .Must(d => !d.HasValue || d.Value > 0)
            .WithErrorCode("VAL_INVALID_DISTRICT")
            .WithMessage("DistrictId must be greater than 0.");
    }
}

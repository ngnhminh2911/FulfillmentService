namespace Fulfillment.Application.Contracts.Warehouse;

using System;
using FluentValidation;

public static class WarehouseValidationRules
{
    public static void ApplyRequiredLocationRules<T>(
        AbstractValidator<T> validator,
        Func<T, int> getProvinceId,
        Func<T, int> getDistrictId,
        Func<T, string?> getWardCode)
    {
        validator.RuleFor(x => getProvinceId(x))
            .GreaterThan(0)
            .WithErrorCode("VAL_INVALID_PROVINCE")
            .WithMessage("ProvinceId must be greater than 0.");

        validator.RuleFor(x => getDistrictId(x))
            .GreaterThan(0)
            .WithErrorCode("VAL_INVALID_DISTRICT")
            .WithMessage("DistrictId must be greater than 0.");

        validator.RuleFor(x => getWardCode(x))
            .Must(w => !string.IsNullOrWhiteSpace(w))
            .WithErrorCode("VAL_INVALID_WARD")
            .WithMessage("WardCode is required.");
    }
}

public sealed class CreateWarehouseRequestValidator : AbstractValidator<CreateWarehouseRequest>
{
    public CreateWarehouseRequestValidator()
    {
        RuleFor(x => x.Code).NotEmpty().WithMessage("Warehouse code is required.");
        RuleFor(x => x.Name).NotEmpty().WithMessage("Warehouse name is required.");

        WarehouseValidationRules.ApplyRequiredLocationRules(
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
        RuleFor(x => x.ProvinceId)
            .Must(p => !p.HasValue || p.Value > 0)
            .WithErrorCode("VAL_INVALID_PROVINCE")
            .WithMessage("ProvinceId must be greater than 0.");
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

        WarehouseValidationRules.ApplyRequiredLocationRules(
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
        RuleFor(x => x.ProvinceId)
            .Must(p => !p.HasValue || p.Value > 0)
            .WithErrorCode("VAL_INVALID_PROVINCE")
            .WithMessage("ProvinceId must be greater than 0.");
        RuleFor(x => x.DistrictId)
            .Must(d => !d.HasValue || d.Value > 0)
            .WithErrorCode("VAL_INVALID_DISTRICT")
            .WithMessage("DistrictId must be greater than 0.");
    }
}

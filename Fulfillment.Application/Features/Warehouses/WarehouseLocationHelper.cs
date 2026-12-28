namespace Fulfillment.Application.Features.Warehouses;

using System;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Interfaces;
using Fulfillment.Application.Interfaces.Shipping;
using Fulfillment.Application.Contracts.Shipping;
using Fulfillment.Application.Contracts.Warehouse;
using Fulfillment.Domain.Entities;
using Fulfillment.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

internal static class WarehouseLocationHelper
{
    public static async Task<Result<ShippingLocationValidationResponse>> EnsureVerifiedAddressAsync(
        IShippingLocationService locations,
        int provinceId,
        int districtId,
        string wardCode,
        CancellationToken cancellationToken)
    {
        var ward = wardCode.Trim();
        if (provinceId <= 0 || districtId <= 0 || string.IsNullOrEmpty(ward))
            return Error.Validation("WAREHOUSE_ADDRESS_INCOMPLETE", "ProvinceId, DistrictId and WardCode are required.");

        try
        {
            var result = await locations.ValidateLocationAsync(
                new ValidateShippingLocationRequest(provinceId, districtId, ward),
                cancellationToken);

            if (!result.IsValid)
                return Error.Validation("VAL_INVALID_LOCATION", result.Message ?? "The province, district and ward do not match.");

            return Result.Success(result);
        }
        catch (BusinessRuleValidationException ex)
        {
            return new Error(ex.ErrorCode, ex.Message, ex.StatusCode);
        }
    }

    public static async Task<Result<Warehouse>> ApplyUpdateToEntityAsync(
        IShippingLocationService locations,
        Warehouse warehouse,
        WarehousePatch patch,
        bool checkOnlyIfAddressProvided,
        CancellationToken cancellationToken)
    {
        if (patch.ProvinceId is <= 0)
            return Error.Validation("VAL_INVALID_PROVINCE", "ProvinceId must be greater than 0.");

        if (patch.DistrictId is <= 0)
            return Error.Validation("VAL_INVALID_DISTRICT", "DistrictId must be greater than 0.");

        var targetProvince = patch.ProvinceId ?? warehouse.ProvinceId;
        var targetDistrict = patch.DistrictId ?? warehouse.DistrictId;
        var targetWard = !string.IsNullOrWhiteSpace(patch.WardCode)
            ? patch.WardCode.Trim()
            : (patch.WardCode is null ? warehouse.WardCode : string.Empty);

        var shouldVerifyAddress = checkOnlyIfAddressProvided
            ? (patch.ProvinceId.HasValue || patch.DistrictId.HasValue || patch.WardCode != null)
            : (targetProvince != warehouse.ProvinceId || targetDistrict != warehouse.DistrictId || targetWard != warehouse.WardCode);

        ShippingLocationValidationResponse? verified = null;
        if (shouldVerifyAddress)
        {
            var verifiedResult = await EnsureVerifiedAddressAsync(locations, targetProvince, targetDistrict, targetWard, cancellationToken);
            if (verifiedResult.IsFailure)
                return verifiedResult.Error;
            verified = verifiedResult.Value;
        }

        WarehouseMapper.ApplyToEntity(
            warehouse,
            patch,
            targetProvince,
            targetDistrict,
            targetWard,
            shouldVerifyAddress || !string.IsNullOrWhiteSpace(patch.ProvinceName),
            verified?.ProvinceName);

        return warehouse;
    }

    public static async Task<string> GenerateUniqueCodeAsync(
        IFulfillmentDbContext dbContext,
        Guid seedId,
        CancellationToken cancellationToken)
    {
        var generatedCode = "WH_" + seedId.ToString("N")[..8].ToUpperInvariant();
        var isCodeTaken = await dbContext.Warehouses.AnyAsync(w => w.Code == generatedCode, cancellationToken);
        return isCodeTaken
            ? "WH_" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()
            : generatedCode;
    }
}

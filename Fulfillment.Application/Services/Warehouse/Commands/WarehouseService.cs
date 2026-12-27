namespace Fulfillment.Application.Services.Warehouse;

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Fulfillment.Application.Common;
using Fulfillment.Application.Common.Extensions;
using Fulfillment.Application.Common.Models;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Exceptions;
using Fulfillment.Application.Interfaces;
using Fulfillment.Application.Interfaces.Shipping;
using Fulfillment.Application.Services.Shipping;
using Fulfillment.Domain.Entities;
using Fulfillment.Domain.Exceptions;

public class WarehouseService : IWarehouseService
{
    private readonly IFulfillmentDbContext _dbContext;
    private readonly IShippingLocationService _locations;

    public WarehouseService(IFulfillmentDbContext dbContext, IShippingLocationService locations)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _locations = locations ?? throw new ArgumentNullException(nameof(locations));
    }

    public async Task<Result<InternalWarehouseResponse>> CreateInternalAsync(InternalCreateWarehouseRequest request, CancellationToken cancellationToken = default)
    {
        var effectiveSellerId = request.EffectiveSellerId;
        var existingWarehouse = await _dbContext.Warehouses
            .FirstOrDefaultAsync(w => w.IsActive && w.SellerId == effectiveSellerId, cancellationToken);

        if (existingWarehouse != null)
        {
            return new InternalWarehouseResponse(
                existingWarehouse.Id,
                effectiveSellerId,
                "ACTIVE",
                existingWarehouse.CreatedAt);
        }

        var generatedCode = await GenerateUniqueCodeAsync(effectiveSellerId, cancellationToken);

        var warehouseResult = await BuildVerifiedWarehouseAsync(
            generatedCode,
            effectiveSellerId,
            request.ProvinceId,
            request.DistrictId,
            request.WardCode,
            new WarehousePatch(
                request.ShopName,
                request.PickupAddress,
                request.ContactPhone,
                request.ProvinceId,
                request.DistrictId,
                request.WardCode,
                request.ProvinceName,
                GhnShopId: null),
            cancellationToken);

        if (warehouseResult.IsFailure)
            return warehouseResult.Error;

        var warehouse = warehouseResult.Value;
        _dbContext.Warehouses.Add(warehouse);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return new InternalWarehouseResponse(
            warehouse.Id,
            effectiveSellerId,
            "ACTIVE",
            warehouse.CreatedAt);
    }

    public async Task<Result<WarehouseDto>> UpdateAsync(Guid id, UpdateWarehouseRequest request, Guid currentUserId, bool isAdmin = false, CancellationToken cancellationToken = default)
    {
        var warehouseResult = await GetOwnedWarehouseOrFailureAsync(id, currentUserId, isAdmin, "You do not have permission to update this warehouse.", cancellationToken);
        if (warehouseResult.IsFailure)
            return warehouseResult.Error;

        var patch = new WarehousePatch(
            request.Name,
            request.Address,
            request.ContactPhone,
            request.ProvinceId,
            request.DistrictId,
            request.WardCode,
            request.ProvinceName,
            request.GhnShopId);

        var applyResult = await ApplyUpdateToEntityAsync(warehouseResult.Value, patch, checkOnlyIfAddressProvided: true, cancellationToken);
        if (applyResult.IsFailure)
            return applyResult.Error;

        await _dbContext.SaveChangesAsync(cancellationToken);
        return WarehouseMapper.ToDto(warehouseResult.Value);
    }

    public async Task<Result<WarehouseDto>> GetOrProvisionForSellerAsync(
        Guid userId,
        string? shopName = null,
        string? address = null,
        CancellationToken cancellationToken = default)
    {
        var warehouse = await _dbContext.Warehouses
            .AsNoTracking()
            .FirstOrDefaultAsync(w => w.SellerId == userId && w.IsActive, cancellationToken);

        if (warehouse == null)
        {
            return Error.NotFound(
                "WAREHOUSE_NOT_FOUND",
                "No active warehouse found for this seller. A warehouse with a complete province, district, and ward address must be created first.");
        }

        return WarehouseMapper.ToDto(warehouse);
    }

    public async Task<Result<WarehouseDto>> UpdateBySellerIdAsync(
        Guid sellerId,
        InternalUpdateSellerWarehouseRequest request,
        CancellationToken cancellationToken = default)
    {
        var warehouse = await _dbContext.Warehouses
            .FirstOrDefaultAsync(w => w.SellerId == sellerId && w.IsActive, cancellationToken);

        if (warehouse == null)
            return Error.NotFound("WAREHOUSE_NOT_FOUND", $"No active warehouse found for seller '{sellerId}'.");

        var patch = new WarehousePatch(
            request.ShopName,
            request.PickupAddress,
            request.ContactPhone,
            request.ProvinceId,
            request.DistrictId,
            request.WardCode,
            request.ProvinceName,
            GhnShopId: null);

        var applyResult = await ApplyUpdateToEntityAsync(warehouse, patch, checkOnlyIfAddressProvided: false, cancellationToken);
        if (applyResult.IsFailure)
            return applyResult.Error;

        await _dbContext.SaveChangesAsync(cancellationToken);
        return WarehouseMapper.ToDto(warehouse);
    }

    public async Task<bool> DeleteBySellerIdAsync(Guid sellerId, CancellationToken cancellationToken = default)
    {
        var warehouse = await _dbContext.Warehouses
            .FirstOrDefaultAsync(w => w.SellerId == sellerId, cancellationToken);

        if (warehouse == null)
            return false;

        warehouse.IsActive = false;
        await _dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    // ==================== PRIVATE SHARED HELPERS ====================

    private async Task<Result<Warehouse>> GetOwnedWarehouseOrFailureAsync(
        Guid id,
        Guid currentUserId,
        bool isAdmin,
        string forbiddenMessage,
        CancellationToken cancellationToken)
    {
        var warehouseResult = await _dbContext.FindOrFailureAsync<Warehouse>(
            id,
            Error.NotFound("WAREHOUSE_NOT_FOUND", $"Warehouse with ID '{id}' was not found."),
            cancellationToken: cancellationToken);
        if (warehouseResult.IsFailure)
            return warehouseResult.Error;

        var warehouse = warehouseResult.Value;
        var accessResult = warehouse.EnsureAccessibleBy(currentUserId, isAdmin, forbiddenMessage);
        if (accessResult.IsFailure)
            return accessResult.Error;

        return warehouse;
    }

    private async Task<Result<ShippingLocationValidationResponse>> EnsureVerifiedAddressAsync(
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
            var result = await _locations.ValidateLocationAsync(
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

    private async Task<Result<Warehouse>> BuildVerifiedWarehouseAsync(
        string code,
        Guid? sellerId,
        int provinceId,
        int districtId,
        string wardCode,
        WarehousePatch data,
        CancellationToken cancellationToken)
    {
        var verifiedResult = await EnsureVerifiedAddressAsync(provinceId, districtId, wardCode, cancellationToken);
        if (verifiedResult.IsFailure)
            return verifiedResult.Error;

        return WarehouseMapper.ToEntity(code, sellerId, data, provinceId, districtId, wardCode, verifiedResult.Value.ProvinceName);
    }

    private async Task<Result<Warehouse>> ApplyUpdateToEntityAsync(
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
            var verifiedResult = await EnsureVerifiedAddressAsync(targetProvince, targetDistrict, targetWard, cancellationToken);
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

    private async Task<string> GenerateUniqueCodeAsync(Guid seedId, CancellationToken cancellationToken)
    {
        var generatedCode = "WH_" + seedId.ToString("N")[..8].ToUpperInvariant();
        var isCodeTaken = await _dbContext.Warehouses.AnyAsync(w => w.Code == generatedCode, cancellationToken);
        return isCodeTaken
            ? "WH_" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()
            : generatedCode;
    }
}

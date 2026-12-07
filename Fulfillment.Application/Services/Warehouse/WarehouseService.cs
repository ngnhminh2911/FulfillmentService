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

    private sealed record WarehousePatch(
        string? Name,
        string? Address,
        string? ContactPhone,
        int? ProvinceId,
        int? DistrictId,
        string? WardCode,
        string? ProvinceName,
        int? GhnShopId);

    public WarehouseService(IFulfillmentDbContext dbContext, IShippingLocationService locations)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _locations = locations ?? throw new ArgumentNullException(nameof(locations));
    }

    public async Task<Result<WarehouseDto>> CreateAsync(CreateWarehouseRequest request, Guid? sellerId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var targetSellerId = sellerId.HasValue && sellerId.Value != Guid.Empty ? sellerId : null;
        var sellerCheck = await EnsureSellerAvailableAsync(targetSellerId, cancellationToken);
        if (sellerCheck.IsFailure)
            return sellerCheck.Error;

        var normalizedCode = request.Code.Trim().ToUpperInvariant();
        var codeCheck = await EnsureCodeAvailableAsync(normalizedCode, cancellationToken);
        if (codeCheck.IsFailure)
            return codeCheck.Error;

        var warehouseResult = await BuildVerifiedWarehouseAsync(
            normalizedCode,
            targetSellerId,
            new WarehousePatch(
                request.Name,
                request.Address,
                request.ContactPhone,
                request.ProvinceId,
                request.DistrictId,
                request.WardCode,
                request.ProvinceName,
                request.GhnShopId),
            cancellationToken);

        if (warehouseResult.IsFailure)
            return warehouseResult.Error;

        var warehouse = warehouseResult.Value;
        _dbContext.Warehouses.Add(warehouse);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return MapToDto(warehouse);
    }

    public async Task<Result<InternalWarehouseResponse>> CreateInternalAsync(InternalCreateWarehouseRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var existingWarehouse = await _dbContext.Warehouses
            .FirstOrDefaultAsync(
                w => w.IsActive && (w.SellerId == request.SellerId || (request.UserId != Guid.Empty && w.SellerId == request.UserId)),
                cancellationToken);

        if (existingWarehouse != null)
        {
            var hasAddress = existingWarehouse.ProvinceId.HasValue && existingWarehouse.DistrictId.HasValue && !string.IsNullOrWhiteSpace(existingWarehouse.WardCode);
            var givesAddress = request.ProvinceId.HasValue || request.DistrictId.HasValue || !string.IsNullOrWhiteSpace(request.WardCode);
            if (!hasAddress && givesAddress)
            {
                var patch = new WarehousePatch(
                    Name: null,
                    Address: request.PickupAddress,
                    ContactPhone: request.ContactPhone,
                    ProvinceId: request.ProvinceId,
                    DistrictId: request.DistrictId,
                    WardCode: request.WardCode,
                    ProvinceName: request.ProvinceName,
                    GhnShopId: null);

                var applyResult = await ApplyUpdateToEntityAsync(existingWarehouse, patch, checkOnlyIfAddressProvided: true, cancellationToken);
                if (applyResult.IsFailure)
                    return applyResult.Error;

                await _dbContext.SaveChangesAsync(cancellationToken);
            }

            return new InternalWarehouseResponse(
                existingWarehouse.Id,
                request.SellerId,
                existingWarehouse.IsDisabled ? "INACTIVE" : "ACTIVE",
                existingWarehouse.CreatedAt);
        }

        var effectiveSellerId = request.UserId != Guid.Empty ? request.UserId : request.SellerId;
        var generatedCode = await GenerateUniqueCodeAsync(effectiveSellerId, cancellationToken);

        var warehouseResult = await BuildVerifiedWarehouseAsync(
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
            cancellationToken);

        if (warehouseResult.IsFailure)
            return warehouseResult.Error;

        var warehouse = warehouseResult.Value;
        _dbContext.Warehouses.Add(warehouse);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return new InternalWarehouseResponse(
            warehouse.Id,
            request.SellerId,
            "ACTIVE",
            warehouse.CreatedAt);
    }

    public async Task<Result<WarehouseDto>> UpdateAsync(Guid id, UpdateWarehouseRequest request, Guid currentUserId, bool isAdmin = false, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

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
        return MapToDto(warehouseResult.Value);
    }

    public async Task<Result<WarehouseDto>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var warehouseResult = await _dbContext.FindOrFailureAsync<Warehouse>(id, "WAREHOUSE_NOT_FOUND", cancellationToken: cancellationToken);
        return warehouseResult.IsSuccess ? MapToDto(warehouseResult.Value) : warehouseResult.Error;
    }

    public async Task<WarehouseDto?> GetBySellerIdAsync(Guid sellerId, CancellationToken cancellationToken = default)
    {
        var warehouse = await _dbContext.Warehouses
            .AsNoTracking()
            .FirstOrDefaultAsync(w => w.SellerId == sellerId && w.IsActive, cancellationToken);

        if (warehouse == null)
        {
            var seedUserId = Guid.Parse("cccccccc-3333-3333-3333-333333333333");
            var seedProfileId = Guid.Parse("cccccccc-3333-3333-3333-333333333334");

            if (sellerId == seedUserId)
            {
                warehouse = await _dbContext.Warehouses
                    .AsNoTracking()
                    .FirstOrDefaultAsync(w => w.SellerId == seedProfileId && w.IsActive, cancellationToken);
            }
            else if (sellerId == seedProfileId)
            {
                warehouse = await _dbContext.Warehouses
                    .AsNoTracking()
                    .FirstOrDefaultAsync(w => w.SellerId == seedUserId && w.IsActive, cancellationToken);
            }
        }

        return warehouse == null ? null : MapToDto(warehouse);
    }

    public async Task<WarehouseDto?> GetForSellerAsync(
        Guid userId,
        Guid? sellerProfileId = null,
        string? shopName = null,
        string? address = null,
        CancellationToken cancellationToken = default)
    {
        var warehouse = await _dbContext.Warehouses
            .AsNoTracking()
            .FirstOrDefaultAsync(w => w.SellerId == userId && w.IsActive, cancellationToken);
        if (warehouse is not null)
            return MapToDto(warehouse);

        if (sellerProfileId.HasValue && sellerProfileId.Value != Guid.Empty)
        {
            var legacy = await _dbContext.Warehouses
                .AsNoTracking()
                .FirstOrDefaultAsync(w => w.SellerId == sellerProfileId.Value && w.IsActive, cancellationToken);
            if (legacy is not null)
                return MapToDto(legacy);
        }

        return null;
    }

    public async Task<WarehouseDto?> GetOrProvisionForSellerAsync(
        Guid userId,
        Guid? sellerProfileId = null,
        string? shopName = null,
        string? address = null,
        CancellationToken cancellationToken = default)
    {
        var warehouse = await _dbContext.Warehouses
            .FirstOrDefaultAsync(w => w.SellerId == userId && w.IsActive, cancellationToken);

        if (warehouse == null && sellerProfileId.HasValue && sellerProfileId.Value != Guid.Empty)
        {
            var profileWarehouse = await _dbContext.Warehouses
                .FirstOrDefaultAsync(w => w.SellerId == sellerProfileId.Value && w.IsActive, cancellationToken);

            if (profileWarehouse != null)
            {
                profileWarehouse.SellerId = userId;
                if (!string.IsNullOrWhiteSpace(shopName) && profileWarehouse.Name != shopName.Trim())
                    profileWarehouse.Name = shopName.Trim();
                if (!string.IsNullOrWhiteSpace(address) && profileWarehouse.Address != address.Trim())
                    profileWarehouse.Address = address.Trim();
                await _dbContext.SaveChangesAsync(cancellationToken);
                return MapToDto(profileWarehouse);
            }
        }

        if (warehouse == null)
        {
            var generatedCode = await GenerateUniqueCodeAsync(userId, cancellationToken);
            var resolvedName = !string.IsNullOrWhiteSpace(shopName)
                ? shopName.Trim()
                : $"Kho Riêng Gian Hàng ({generatedCode})";
            var resolvedAddress = !string.IsNullOrWhiteSpace(address)
                ? address.Trim()
                : "Kho hàng riêng của Seller";

            warehouse = new Warehouse
            {
                Code = generatedCode,
                Name = resolvedName,
                SellerId = userId,
                Address = resolvedAddress,
                IsActive = true
            };

            _dbContext.Warehouses.Add(warehouse);
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        return MapToDto(warehouse);
    }

    public async Task<Result<WarehouseDto>> UpdateBySellerIdAsync(
        Guid sellerId,
        InternalUpdateSellerWarehouseRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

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
        return MapToDto(warehouse);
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

    public async Task<PagedData<WarehouseDto>> ListActiveAsync(int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var (safePage, safePageSize) = PaginationConstants.Normalize(page, pageSize);

        var query = _dbContext.Warehouses
            .AsNoTracking()
            .Where(w => w.IsActive);

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderBy(w => w.Name)
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .Select(w => new WarehouseDto(
                w.Id, w.Code, w.Name, w.Address, w.ContactPhone,
                w.ProvinceName, w.DistrictId, w.WardCode, w.GhnShopId,
                !w.IsActive, w.SellerId, w.ProvinceId))
            .ToListAsync(cancellationToken);

        return new PagedData<WarehouseDto>(items, PaginationMetadata.Create(safePage, safePageSize, totalCount));
    }

    public async Task<PagedData<WarehouseDto>> SearchWarehousesAsync(
        int page,
        int pageSize,
        string? keyword = null,
        string? provinceName = null,
        int? provinceId = null,
        int? districtId = null,
        bool? isActive = null,
        Guid? sellerId = null,
        CancellationToken cancellationToken = default)
    {
        var (safePage, safePageSize) = PaginationConstants.Normalize(page, pageSize);

        var query = _dbContext.Warehouses.AsNoTracking();

        if (isActive.HasValue)
            query = query.Where(w => w.IsActive == isActive.Value);
        if (sellerId.HasValue && sellerId.Value != Guid.Empty)
            query = query.Where(w => w.SellerId == sellerId.Value);
        if (provinceId.HasValue && provinceId.Value > 0)
            query = query.Where(w => w.ProvinceId == provinceId.Value);
        if (districtId.HasValue && districtId.Value > 0)
            query = query.Where(w => w.DistrictId == districtId.Value);

        if (!string.IsNullOrWhiteSpace(provinceName))
        {
            var pName = provinceName.Trim().ToLower();
            query = query.Where(w => w.ProvinceName != null && w.ProvinceName.ToLower().Contains(pName));
        }

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var kw = keyword.Trim().ToLower();
            query = query.Where(w => w.Name.ToLower().Contains(kw) ||
                                     w.Code.ToLower().Contains(kw) ||
                                     (w.Address != null && w.Address.ToLower().Contains(kw)) ||
                                     (w.ContactPhone != null && w.ContactPhone.ToLower().Contains(kw)));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(w => w.CreatedAt)
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .Select(w => new WarehouseDto(
                w.Id, w.Code, w.Name, w.Address, w.ContactPhone,
                w.ProvinceName, w.DistrictId, w.WardCode, w.GhnShopId,
                !w.IsActive, w.SellerId, w.ProvinceId))
            .ToListAsync(cancellationToken);

        return new PagedData<WarehouseDto>(items, PaginationMetadata.Create(safePage, safePageSize, totalCount));
    }

    public async Task<Result<WarehouseDto>> SetActiveStatusAsync(Guid id, bool isActive, Guid currentUserId = default, bool isAdmin = false, CancellationToken cancellationToken = default)
    {
        var warehouseResult = await GetOwnedWarehouseOrFailureAsync(id, currentUserId, isAdmin, "You do not have permission to change status of this warehouse.", cancellationToken);
        if (warehouseResult.IsFailure)
            return warehouseResult.Error;

        var warehouse = warehouseResult.Value;
        warehouse.IsActive = isActive;
        await _dbContext.SaveChangesAsync(cancellationToken);

        return MapToDto(warehouse);
    }

    // ==================== PRIVATE SHARED HELPERS ====================

    private async Task<Result> EnsureSellerAvailableAsync(Guid? effectiveSellerId, CancellationToken cancellationToken)
    {
        if (!effectiveSellerId.HasValue || effectiveSellerId.Value == Guid.Empty)
            return Result.Success();

        var alreadyExists = await _dbContext.Warehouses
            .AnyAsync(w => w.SellerId == effectiveSellerId.Value && w.IsActive, cancellationToken);

        return alreadyExists
            ? Result.Failure(Error.Validation("SELLER_ALREADY_HAS_WAREHOUSE", "A warehouse is already registered for this seller account."))
            : Result.Success();
    }

    private async Task<Result> EnsureCodeAvailableAsync(string normalizedCode, CancellationToken cancellationToken)
    {
        var isCodeTaken = await _dbContext.Warehouses
            .AnyAsync(w => w.Code == normalizedCode, cancellationToken);

        return isCodeTaken
            ? Result.Failure(Error.Validation("WAREHOUSE_CODE_TAKEN", $"Warehouse code '{normalizedCode}' is already in use."))
            : Result.Success();
    }

    private async Task<Result<Warehouse>> GetOwnedWarehouseOrFailureAsync(
        Guid id,
        Guid currentUserId,
        bool isAdmin,
        string forbiddenMessage,
        CancellationToken cancellationToken)
    {
        var warehouseResult = await _dbContext.FindOrFailureAsync<Warehouse>(id, "WAREHOUSE_NOT_FOUND", cancellationToken: cancellationToken);
        if (warehouseResult.IsFailure)
            return warehouseResult.Error;

        var warehouse = warehouseResult.Value;
        if (!isAdmin && currentUserId != Guid.Empty && warehouse.SellerId != currentUserId)
            return Error.Forbidden("FORBIDDEN", forbiddenMessage);

        return warehouse;
    }

    private async Task<Result<ShippingLocationValidationResponse?>> EnsureVerifiedAddressAsync(
        int? provinceId,
        int? districtId,
        string? wardCode,
        CancellationToken cancellationToken)
    {
        var ward = wardCode?.Trim();
        if (!provinceId.HasValue && !districtId.HasValue && string.IsNullOrEmpty(ward))
            return Result.Success<ShippingLocationValidationResponse?>(null);

        if (!provinceId.HasValue || !districtId.HasValue || string.IsNullOrEmpty(ward))
            return Error.Validation("WAREHOUSE_ADDRESS_INCOMPLETE", "The province, district and ward of a warehouse address must be given together.");

        try
        {
            var result = await _locations.ValidateLocationAsync(
                new ValidateShippingLocationRequest(provinceId.Value, districtId.Value, ward),
                cancellationToken);

            if (!result.IsValid)
                return Error.Validation("VAL_INVALID_LOCATION", result.Message ?? "The province, district and ward do not match.");

            return Result.Success<ShippingLocationValidationResponse?>(result);
        }
        catch (BusinessRuleValidationException ex)
        {
            return new Error(ex.ErrorCode, ex.Message, ex.StatusCode);
        }
    }

    private async Task<Result<Warehouse>> BuildVerifiedWarehouseAsync(
        string code,
        Guid? sellerId,
        WarehousePatch data,
        CancellationToken cancellationToken)
    {
        var verifiedResult = await EnsureVerifiedAddressAsync(data.ProvinceId, data.DistrictId, data.WardCode, cancellationToken);
        if (verifiedResult.IsFailure)
            return verifiedResult.Error;

        var warehouse = new Warehouse
        {
            Code = code,
            Name = (data.Name ?? string.Empty).Trim(),
            SellerId = sellerId,
            Address = data.Address?.Trim(),
            ContactPhone = data.ContactPhone?.Trim(),
            GhnShopId = data.GhnShopId,
            IsActive = true
        };
        warehouse.ApplyLocation(
            data.ProvinceId,
            data.DistrictId,
            data.WardCode,
            data.ProvinceName ?? verifiedResult.Value?.ProvinceName);

        return warehouse;
    }

    private async Task<Result<Warehouse>> ApplyUpdateToEntityAsync(
        Warehouse warehouse,
        WarehousePatch patch,
        bool checkOnlyIfAddressProvided,
        CancellationToken cancellationToken)
    {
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

        if (!string.IsNullOrWhiteSpace(patch.Name))
            warehouse.Name = patch.Name.Trim();
        if (patch.Address != null)
            warehouse.Address = patch.Address.Trim();
        if (patch.ContactPhone != null)
            warehouse.ContactPhone = patch.ContactPhone.Trim();
        if (patch.GhnShopId.HasValue)
            warehouse.GhnShopId = patch.GhnShopId.Value;

        if (shouldVerifyAddress || !string.IsNullOrWhiteSpace(patch.ProvinceName))
        {
            warehouse.ApplyLocation(
                targetProvince,
                targetDistrict,
                targetWard,
                !string.IsNullOrWhiteSpace(patch.ProvinceName) ? patch.ProvinceName : verified?.ProvinceName);
        }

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

    private static WarehouseDto MapToDto(Warehouse w) =>
        new WarehouseDto(
            w.Id,
            w.Code,
            w.Name,
            w.Address,
            w.ContactPhone,
            w.ProvinceName,
            w.DistrictId,
            w.WardCode,
            w.GhnShopId,
            !w.IsActive,
            w.SellerId,
            w.ProvinceId);
}

namespace Fulfillment.Application.Services.Warehouse;

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common;
using Fulfillment.Application.Common.Extensions;
using Fulfillment.Application.Common.Models;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Interfaces;
using Fulfillment.Domain.Entities;
using Microsoft.EntityFrameworkCore;

public sealed class WarehouseQueryService : IWarehouseQueryService
{
    private readonly IFulfillmentDbContext _dbContext;

    public WarehouseQueryService(IFulfillmentDbContext dbContext)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    public async Task<Result<WarehouseDto>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var warehouseResult = await _dbContext.FindOrFailureAsync<Warehouse>(id, "WAREHOUSE_NOT_FOUND", cancellationToken: cancellationToken);
        return warehouseResult.IsSuccess ? WarehouseMapper.ToDto(warehouseResult.Value) : warehouseResult.Error;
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

        return warehouse == null ? null : WarehouseMapper.ToDto(warehouse);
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
            return WarehouseMapper.ToDto(warehouse);

        if (sellerProfileId.HasValue && sellerProfileId.Value != Guid.Empty)
        {
            var legacy = await _dbContext.Warehouses
                .AsNoTracking()
                .FirstOrDefaultAsync(w => w.SellerId == sellerProfileId.Value && w.IsActive, cancellationToken);
            if (legacy is not null)
                return WarehouseMapper.ToDto(legacy);
        }

        return null;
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
}

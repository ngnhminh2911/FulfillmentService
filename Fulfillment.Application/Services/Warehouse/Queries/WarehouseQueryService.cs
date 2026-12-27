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

    public async Task<Result<WarehouseDto>> GetBySellerIdAsync(Guid sellerId, CancellationToken cancellationToken = default)
    {
        var warehouseResult = await _dbContext.FindOrFailureAsync<Warehouse>(
            w => w.SellerId == sellerId && w.IsActive,
            Error.NotFound("WAREHOUSE_NOT_FOUND", $"No active warehouse found for seller '{sellerId}'."),
            asNoTracking: true,
            cancellationToken);

        return warehouseResult.Map(WarehouseMapper.ToDto);
    }

    public Task<PagedData<WarehouseDto>> ListActiveAsync(int page, int pageSize, CancellationToken cancellationToken = default)
        => _dbContext.Warehouses
            .AsNoTracking()
            .Where(w => w.IsActive)
            .OrderBy(w => w.Name)
            .ToPagedDataAsync(page, pageSize, WarehouseMapper.DtoProjection, cancellationToken: cancellationToken);

    public Task<PagedData<WarehouseDto>> SearchWarehousesAsync(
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

        return query
            .OrderByDescending(w => w.CreatedAt)
            .ToPagedDataAsync(page, pageSize, WarehouseMapper.DtoProjection, cancellationToken: cancellationToken);
    }
}

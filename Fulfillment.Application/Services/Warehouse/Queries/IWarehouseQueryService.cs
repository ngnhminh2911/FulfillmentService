namespace Fulfillment.Application.Services.Warehouse;

using System;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Models;
using Fulfillment.Application.Common.Results;

public interface IWarehouseQueryService
{
    Task<Result<WarehouseDto>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<Result<WarehouseDto>> GetBySellerIdAsync(Guid sellerId, CancellationToken cancellationToken = default);

    Task<WarehouseDto?> GetForSellerAsync(
        Guid userId,
        Guid? sellerProfileId = null,
        string? shopName = null,
        string? address = null,
        CancellationToken cancellationToken = default);

    Task<PagedData<WarehouseDto>> ListActiveAsync(int page, int pageSize, CancellationToken cancellationToken = default);

    Task<PagedData<WarehouseDto>> SearchWarehousesAsync(
        int page,
        int pageSize,
        string? keyword = null,
        string? provinceName = null,
        int? provinceId = null,
        int? districtId = null,
        bool? isActive = null,
        Guid? sellerId = null,
        CancellationToken cancellationToken = default);
}

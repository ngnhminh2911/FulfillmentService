namespace Fulfillment.Application.Services.Warehouse;

using System;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Models;
using Fulfillment.Application.Common.Results;

public interface IWarehouseService
{
    Task<Result<WarehouseDto>> CreateAsync(CreateWarehouseRequest request, Guid? sellerId, CancellationToken cancellationToken = default);

    Task<Result<InternalWarehouseResponse>> CreateInternalAsync(InternalCreateWarehouseRequest request, CancellationToken cancellationToken = default);

    Task<Result<WarehouseDto>> UpdateAsync(Guid id, UpdateWarehouseRequest request, Guid currentUserId, bool isAdmin = false, CancellationToken cancellationToken = default);

    Task<Result<WarehouseDto>> SetActiveStatusAsync(Guid id, bool isActive, Guid currentUserId = default, bool isAdmin = false, CancellationToken cancellationToken = default);

    Task<WarehouseDto?> GetOrProvisionForSellerAsync(
        Guid userId,
        Guid? sellerProfileId = null,
        string? shopName = null,
        string? address = null,
        CancellationToken cancellationToken = default);

    Task<Result<WarehouseDto>> UpdateBySellerIdAsync(
        Guid sellerId,
        InternalUpdateSellerWarehouseRequest request,
        CancellationToken cancellationToken = default);

    Task<bool> DeleteBySellerIdAsync(Guid sellerId, CancellationToken cancellationToken = default);
}

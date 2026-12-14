namespace Fulfillment.Application.Services.Shipment;

using System;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Models;
using Fulfillment.Application.Common.Results;

public interface IShipmentQueryService
{
    Task<Result<PagedData<ShipmentDto>>> ListShipmentsAsync(ShipmentFilterRequest request, Guid currentUserId, bool isAdmin = false, CancellationToken cancellationToken = default);

    Task<Result<ShipmentDto>> GetByTrackingNumberAsync(string trackingNumber, Guid currentUserId = default, bool isAdminOrStaff = false, CancellationToken cancellationToken = default);

    Task<Result<ShipmentDto>> GetByOrderIdAsync(Guid orderId, Guid currentUserId = default, bool isAdminOrStaff = false, CancellationToken cancellationToken = default);

    Task<Result<ShipmentDto>> GetByIdAsync(Guid shipmentId, Guid currentUserId = default, bool isAdminOrStaff = false, CancellationToken cancellationToken = default);
}

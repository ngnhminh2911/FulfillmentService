namespace Fulfillment.Application.Services.Shipment;

using System;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Models;

public interface IShipmentQueryService
{
    Task<PagedData<ShipmentDto>> ListShipmentsAsync(ShipmentFilterRequest request, Guid currentUserId, bool isAdmin = false, CancellationToken cancellationToken = default);

    Task<ShipmentDto> GetByTrackingNumberAsync(string trackingNumber, Guid currentUserId = default, bool isAdminOrStaff = false, CancellationToken cancellationToken = default);

    Task<ShipmentDto> GetByOrderIdAsync(Guid orderId, Guid currentUserId = default, bool isAdminOrStaff = false, CancellationToken cancellationToken = default);

    Task<ShipmentDto> GetByIdAsync(Guid shipmentId, Guid currentUserId = default, bool isAdminOrStaff = false, CancellationToken cancellationToken = default);
}

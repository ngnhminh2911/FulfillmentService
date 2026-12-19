namespace Fulfillment.Application.Services.Shipment;

using System;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Services.Shipping;

public interface IShipmentService
{
    /// <summary>
    /// Cancels a shipment synchronously with the shipping carrier.
    /// Hủy vận đơn và đồng bộ trực tiếp sang hãng vận chuyển (GHN).
    /// </summary>
    Task<Result<CancelShipmentResponse>> CancelShipmentAsync(Guid shipmentId, string? reason, Guid currentUserId, bool isAdmin = false, CancellationToken cancellationToken = default);

    /// <summary>
    /// Generates or retrieves shipping label print token and formatted URL for thermal printing.
    /// Tạo hoặc lấy mã in tem vận chuyển kèm đường dẫn in phiếu gửi hàng GHN (A5, 80x80, 52x70).
    /// </summary>
    Task<Result<PrintShippingLabelResponse>> GetPrintLabelAsync(Guid shipmentId, string pageSize, Guid currentUserId, bool isAdmin = false, CancellationToken cancellationToken = default);

    /// <summary>
    /// Cancels a shipment by order ID (S2S internal endpoint).
    /// </summary>
    Task<Result<CancelShipmentResponse>> CancelShipmentByOrderIdAsync(Guid orderId, string? reason = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates recipient delivery address if shipment has not been picked up by carrier.
    /// </summary>
    Task<Result<ShipmentDto>> UpdateRecipientAddressAsync(Guid orderId, UpdateRecipientAddressRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Synchronizes latest shipment status directly from carrier gateway.
    /// </summary>
    Task<Result<ShipmentDto>> SyncStatusAsync(Guid shipmentId, Guid currentUserId = default, bool isAdminOrStaff = false, CancellationToken cancellationToken = default);

    /// <summary>
    /// Synchronizes latest shipment status directly from carrier gateway by order ID.
    /// </summary>
    Task<Result<ShipmentDto>> SyncStatusByOrderIdAsync(Guid orderId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a new physical shipment with carrier integration and sub-order idempotency.
    /// Khởi tạo vận đơn thực tế gửi sang hãng vận chuyển kèm cơ chế chống trùng lặp theo đơn hàng con (SubOrder).
    /// </summary>
    Task<Result<CreateShipmentResponse>> CreateShipmentAsync(CreateShipmentRequest request, CancellationToken cancellationToken = default);
}

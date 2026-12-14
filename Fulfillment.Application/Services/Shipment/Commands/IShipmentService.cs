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
    /// Calculates estimated shipping fee for a shop cart using carrier gateways with automatic timeout fallback.
    /// Tính toán phí vận chuyển dự kiến cho giỏ hàng của shop qua hãng vận chuyển, có cơ chế dự phòng khi quá thời gian chờ.
    /// </summary>
    Task<Result<ShippingQuoteResponse>> CalculateShippingFeeAsync(ShopShippingQuoteRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a new physical shipment with carrier integration and sub-order idempotency.
    /// Khởi tạo vận đơn thực tế gửi sang hãng vận chuyển kèm cơ chế chống trùng lặp theo đơn hàng con (SubOrder).
    /// </summary>
    Task<Result<CreateShipmentResponse>> CreateShipmentAsync(CreateShipmentRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// [P2-07]
    /// Seller confirms received returned parcel and automatically restores inventory stock.
    /// Người bán xác nhận nhận lại kiện hàng chuyển hoàn và tự động hoàn trả số lượng vào kho.
    /// </summary>
    /// <remarks>
    /// Visual Flowchart: <see href="file:///d:/FSA/FulfillmentService/docs/diagrams/confirm_return_flow.svg">View Flowchart Diagram</see>
    /// </remarks>
    Task<Result<ConfirmReturnResponse>> ConfirmReturnAsync(Guid orderId, Guid currentUserId, bool isAdmin = false, CancellationToken cancellationToken = default);

    /// <summary>
    /// Simulates courier/shipper status milestone updates for sandbox testing.
    /// Updates shipment lifecycle, logs shipment events and audit logs, and dispatches updates to Commerce and Notification services.
    /// </summary>
    Task<Result<SimulateShipperStatusResponse>> SimulateShipperStatusAsync(
        SimulateShipperStatusRequest request,
        string? trackingNumber = null,
        CancellationToken cancellationToken = default);
}

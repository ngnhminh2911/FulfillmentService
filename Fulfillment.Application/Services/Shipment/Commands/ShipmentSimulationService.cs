namespace Fulfillment.Application.Services.Shipment;

using System;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Interfaces;
using Fulfillment.Application.Services.Shipping;
using Fulfillment.Domain.Entities;
using Fulfillment.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

public sealed class ShipmentSimulationService : IShipmentSimulationService
{
    private readonly IFulfillmentDbContext _dbContext;
    private readonly DeliveryNotificationOutbox? _outbox;
    private readonly INotificationClient? _notificationClient;
    private readonly ILogger<ShipmentSimulationService>? _logger;
    private readonly ShippingBehaviorOptions _behavior;

    public ShipmentSimulationService(
        IFulfillmentDbContext dbContext,
        DeliveryNotificationOutbox? outbox = null,
        INotificationClient? notificationClient = null,
        ILogger<ShipmentSimulationService>? logger = null,
        ShippingBehaviorOptions? behavior = null)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _outbox = outbox;
        _notificationClient = notificationClient;
        _logger = logger;
        _behavior = behavior ?? new ShippingBehaviorOptions();
    }

    private static ShipmentEventStatus MapToEventStatus(ShipmentStatus status) => status switch
    {
        ShipmentStatus.ReadyToPick or ShipmentStatus.Packed => ShipmentEventStatus.Created,
        ShipmentStatus.Picking => ShipmentEventStatus.PickedUp,
        ShipmentStatus.InTransit or ShipmentStatus.HandedOver => ShipmentEventStatus.InTransit,
        ShipmentStatus.Delivered => ShipmentEventStatus.Delivered,
        ShipmentStatus.DeliveryFailed => ShipmentEventStatus.DeliveryFailed,
        ShipmentStatus.Returned => ShipmentEventStatus.Returned,
        ShipmentStatus.Returning => ShipmentEventStatus.Returning,
        _ => ShipmentEventStatus.InTransit
    };

    private static Result<ShipmentStatus> ParseTargetStatus(string status)
    {
        if (Enum.TryParse<ShipmentStatus>(status, ignoreCase: true, out var parsed))
            return parsed;

        return status.Trim().ToLowerInvariant() switch
        {
            "ready_to_pick" => ShipmentStatus.ReadyToPick,
            "picking" or "money_collect_picking" => ShipmentStatus.Picking,
            "storing" or "packed" => ShipmentStatus.Packed,
            "picked" => ShipmentStatus.HandedOver,
            "delivering" or "money_collect_delivering" or "transporting" or "sorting" => ShipmentStatus.InTransit,
            "delivered" => ShipmentStatus.Delivered,
            "delivery_fail" => ShipmentStatus.DeliveryFailed,
            "waiting_to_return" or "return" or "returning" or "return_transporting" or "return_sorting" => ShipmentStatus.Returning,
            "returned" or "return_to_origin" => ShipmentStatus.Returned,
            "cancel" or "cancelled" => ShipmentStatus.Cancelled,
            _ => Error.Validation("VAL_INVALID_STATUS", $"Status '{status}' is not recognized.")
        };
    }

    public async Task<Result<SimulateShipperStatusResponse>> SimulateShipperStatusAsync(
        SimulateShipperStatusRequest request,
        string? trackingNumber = null,
        CancellationToken cancellationToken = default)
    {
        var effectiveTracking = !string.IsNullOrWhiteSpace(trackingNumber)
            ? trackingNumber
            : request.TrackingNumber;

        if (string.IsNullOrWhiteSpace(effectiveTracking))
        {
            return Error.Validation("VAL_INVALID_INPUT", "Tracking number or order identifier is required.");
        }

        var trimmed = effectiveTracking.Trim();
        var trimmedLower = trimmed.ToLowerInvariant();
        var isGuid = Guid.TryParse(trimmed, out var orderGuid);

        var shipment = await _dbContext.Shipments
            .Include(s => s.Events)
            .Include(s => s.Warehouse)
            .FirstOrDefaultAsync(s => s.TrackingNumber == trimmed ||
                                      (s.TrackingNumber != null && s.TrackingNumber.ToLower() == trimmedLower) ||
                                      s.GhnOrderCode == trimmed ||
                                      (s.GhnOrderCode != null && s.GhnOrderCode.ToLower() == trimmedLower) ||
                                      (s.SubOrderNo != null && s.SubOrderNo.ToLower() == trimmedLower) ||
                                      s.ClientOrderCode == trimmed ||
                                      (isGuid && (s.OrderId == orderGuid || s.Id == orderGuid)),
                                 cancellationToken);

        if (shipment is null)
            return Error.NotFound("SHIPMENT_NOT_FOUND", $"Shipment '{effectiveTracking}' was not found.");

        var targetStatusResult = ParseTargetStatus(request.Status);
        if (targetStatusResult.IsFailure)
            return targetStatusResult.Error;

        var targetStatus = targetStatusResult.Value;
        var previousStatus = shipment.Status;

        if (!request.Force &&
            !ShipmentStatusTransitions.IsForward(previousStatus, targetStatus) &&
            !ShipmentStatusTransitions.IsRepeatedFailedAttempt(previousStatus, targetStatus))
        {
            return Error.Validation(
                "INVALID_STATUS_TRANSITION",
                $"Cannot transition shipment from '{previousStatus}' to '{targetStatus}'. Life-cycle transitions must move forward.");
        }

        shipment.Status = targetStatus;
        shipment.UpdatedAt = DateTimeOffset.UtcNow;
        if (targetStatus == ShipmentStatus.Delivered)
        {
            shipment.DeliveredAt = DateTimeOffset.UtcNow;
        }

        var rawJson = JsonSerializer.Serialize(request);

        var shipmentEvent = new ShipmentEvent
        {
            ShipmentId = shipment.Id,
            CarrierStatus = request.Status.ToLowerInvariant(),
            Status = MapToEventStatus(targetStatus),
            Description = request.Description ?? $"Simulated shipper update to {targetStatus}.",
            ExternalEventId = "simulated_shipper",
            OccurredAt = DateTimeOffset.UtcNow,
            RawPayload = rawJson,
            ReasonCode = request.ReasonCode,
            Reason = request.Reason,
            ShipperName = request.ShipperName ?? "Simulated Shipper",
            ShipperPhone = request.ShipperPhone ?? "0901234567",
            PodUrl = request.PodUrl,
            WarehouseName = shipment.Warehouse?.Name
        };
        _dbContext.ShipmentEvents.Add(shipmentEvent);

        var auditLog = new WebhookAuditLog
        {
            OrderCode = shipment.TrackingNumber ?? effectiveTracking,
            ClientOrderCode = shipment.OrderId.ToString(),
            EventType = "simulated_shipper_status",
            Status = request.Status,
            RawJson = rawJson,
            ReceivedAt = DateTimeOffset.UtcNow,
            IsProcessed = true,
            ProcessMessage = $"Simulated shipper update from '{previousStatus}' to '{targetStatus}'."
        };

        string? commerceStatusNotified = null;
        var notify = ShipmentStatusTransitions.ShouldNotifyCommerce(targetStatus, _behavior.EmitReturningStatus);
        if (notify)
        {
            commerceStatusNotified = ShipmentStatusTransitions.MapCommerceStatus(targetStatus);
            auditLog.NotifyOrderId = shipment.OrderId;
            auditLog.NotifyStatus = commerceStatusNotified;
            auditLog.NotifyTrackingNumber = shipment.TrackingNumber ?? effectiveTracking;
            auditLog.NotifyDescription = request.Description ?? $"Simulated status update: {targetStatus}";
            auditLog.CommerceNotifyAttempts = 0;
            auditLog.CommerceNotifyNextRetryAt = DateTimeOffset.UtcNow.Add(DeliveryNotificationOutbox.FirstRetryDelay);
        }

        _dbContext.WebhookAuditLogs.Add(auditLog);
        await _dbContext.SaveChangesAsync(cancellationToken);

        if (notify && _outbox != null)
        {
            try
            {
                await _outbox.TrySendAsync(auditLog, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Failed to dispatch outbox notification to CommerceService for Order {OrderId}", shipment.OrderId);
            }

            if (_notificationClient != null)
            {
                try
                {
                    var alertRequest = new DeliveryAlertRequest
                    {
                        OrderId = shipment.OrderId,
                        ShipmentId = shipment.Id,
                        ShopId = shipment.Warehouse?.SellerId ?? shipment.WarehouseId,
                        BuyerUserId = shipment.BuyerId ?? Guid.Empty,
                        SellerUserId = shipment.Warehouse?.SellerId ?? shipment.CreatedBy,
                        TrackingNumber = shipment.TrackingNumber ?? effectiveTracking,
                        Status = commerceStatusNotified!,
                        Note = request.Description ?? request.Reason,
                        ShipperName = request.ShipperName,
                        ShipperPhone = request.ShipperPhone,
                        PodUrl = request.PodUrl,
                        WarehouseName = shipment.Warehouse?.Name,
                        OccurredAt = DateTimeOffset.UtcNow
                    };
                    await _notificationClient.SendDeliveryAlertAsync(alertRequest, cancellationToken);
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex, "Failed to dispatch delivery alert to NotificationService for Order {OrderId}", shipment.OrderId);
                }
            }
        }

        return new SimulateShipperStatusResponse(
            TrackingNumber: shipment.TrackingNumber ?? effectiveTracking,
            OrderId: shipment.OrderId,
            PreviousStatus: previousStatus.ToString(),
            CurrentStatus: targetStatus.ToString(),
            CommerceStatusNotified: commerceStatusNotified,
            IsSuccess: true,
            Message: $"Shipment status successfully transitioned from '{previousStatus}' to '{targetStatus}'.");
    }
}

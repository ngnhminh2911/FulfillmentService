namespace Fulfillment.Application.Features.Shipments.Commands.SyncShipmentStatus;

using System;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Interfaces;
using Fulfillment.Application.Interfaces.Shipping;
using Fulfillment.Application.Contracts.Shipment;
using Fulfillment.Domain.Entities;
using Fulfillment.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

public sealed record SyncShipmentStatusCommand(Guid Id, Guid CurrentUserId, bool IsAdminOrStaff)
    : IRequest<Result<ShipmentDto>>;

public sealed class SyncShipmentStatusCommandHandler(
    IFulfillmentDbContext dbContext,
    ICarrierResolver carrierResolver,
    DeliveryNotificationOutbox? outbox = null,
    INotificationClient? notificationClient = null,
    ILogger<SyncShipmentStatusCommandHandler>? logger = null,
    ShippingBehaviorOptions? behavior = null)
    : IRequestHandler<SyncShipmentStatusCommand, Result<ShipmentDto>>
{
    private readonly ShippingBehaviorOptions _behavior = behavior ?? new ShippingBehaviorOptions();

    public async Task<Result<ShipmentDto>> Handle(SyncShipmentStatusCommand command, CancellationToken cancellationToken)
    {
        var shipment = await dbContext.Shipments
            .Include(s => s.Items)
            .Include(s => s.Events)
            .Include(s => s.Warehouse)
            .FirstOrDefaultAsync(s => s.Id == command.Id, cancellationToken);

        if (shipment is null)
            return Error.NotFound("SHIPMENT_NOT_FOUND", $"Shipment '{command.Id}' was not found.");

        var access = ShipmentMapper.ValidateAccess(shipment, command.CurrentUserId, command.IsAdminOrStaff);
        if (access.IsFailure)
            return access.Error;

        var trackingCode = shipment.GhnOrderCode ?? shipment.TrackingNumber;
        if (string.IsNullOrWhiteSpace(trackingCode))
            return ShipmentMapper.ToDto(shipment);

        var carrier = shipment.Carrier ?? (shipment.CarrierId != Guid.Empty
            ? await dbContext.Carriers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == shipment.CarrierId, cancellationToken)
            : null);
        var gateway = carrierResolver.Get(carrier?.Code);
        var statusResult = await gateway.GetStatusAsync(trackingCode, cancellationToken);

        if (ShipmentStatusTransitions.IsForward(shipment.Status, statusResult.Status))
        {
            var previousStatus = shipment.Status;
            shipment.Status = statusResult.Status;
            shipment.UpdatedAt = DateTimeOffset.UtcNow;
            if (statusResult.Status == ShipmentStatus.Delivered)
                shipment.DeliveredAt = statusResult.UpdatedAt ?? DateTimeOffset.UtcNow;

            shipment.Events.Add(new ShipmentEvent
            {
                ShipmentId = shipment.Id,
                CarrierStatus = statusResult.RawStatus,
                Status = (ShipmentEventStatus)statusResult.Status,
                Description = $"Status synchronized from carrier: {statusResult.Description}",
                OccurredAt = statusResult.UpdatedAt ?? DateTimeOffset.UtcNow,
                WarehouseName = shipment.Warehouse?.Name
            });

            var notify = ShipmentStatusTransitions.ShouldNotifyCommerce(statusResult.Status, _behavior.EmitReturningStatus);
            string? commerceStatusNotified = null;
            WebhookAuditLog? auditLog = null;

            if (notify)
            {
                commerceStatusNotified = ShipmentStatusTransitions.MapCommerceStatus(statusResult.Status);
                auditLog = new WebhookAuditLog
                {
                    OrderCode = shipment.TrackingNumber ?? trackingCode,
                    ClientOrderCode = shipment.OrderId.ToString(),
                    EventType = "carrier_sync_status",
                    Status = statusResult.RawStatus,
                    RawJson = JsonSerializer.Serialize(statusResult),
                    ReceivedAt = DateTimeOffset.UtcNow,
                    IsProcessed = true,
                    ProcessMessage = $"Status synchronized from carrier '{previousStatus}' to '{statusResult.Status}'.",
                    NotifyOrderId = shipment.OrderId,
                    NotifyStatus = commerceStatusNotified,
                    NotifyTrackingNumber = shipment.TrackingNumber ?? trackingCode,
                    NotifyDescription = statusResult.Description ?? $"Synchronized status: {statusResult.Status}",
                    CommerceNotifyAttempts = 0,
                    CommerceNotifyNextRetryAt = DateTimeOffset.UtcNow.Add(DeliveryNotificationOutbox.FirstRetryDelay)
                };
                dbContext.WebhookAuditLogs.Add(auditLog);
            }

            await dbContext.SaveChangesAsync(cancellationToken);

            if (notify && outbox != null && auditLog != null)
            {
                try
                {
                    await outbox.TrySendAsync(auditLog, cancellationToken);
                }
                catch (Exception ex)
                {
                    logger?.LogWarning(ex, "Failed to dispatch outbox notification to CommerceService for Order {OrderId} during status sync", shipment.OrderId);
                }

                if (notificationClient != null)
                {
                    try
                    {
                        await notificationClient.SendDeliveryAlertAsync(new DeliveryAlertRequest
                        {
                            OrderId = shipment.OrderId,
                            ShipmentId = shipment.Id,
                            ShopId = shipment.Warehouse?.SellerId ?? shipment.WarehouseId,
                            BuyerUserId = shipment.BuyerId ?? Guid.Empty,
                            SellerUserId = shipment.Warehouse?.SellerId ?? shipment.CreatedBy,
                            TrackingNumber = shipment.TrackingNumber ?? trackingCode,
                            Status = commerceStatusNotified!,
                            Note = statusResult.Description,
                            WarehouseName = shipment.Warehouse?.Name,
                            OccurredAt = DateTimeOffset.UtcNow
                        }, cancellationToken);
                    }
                    catch (Exception ex)
                    {
                        logger?.LogWarning(ex, "Failed to dispatch delivery alert to NotificationService for Order {OrderId} during status sync", shipment.OrderId);
                    }
                }
            }
        }

        return ShipmentMapper.ToDto(shipment);
    }
}

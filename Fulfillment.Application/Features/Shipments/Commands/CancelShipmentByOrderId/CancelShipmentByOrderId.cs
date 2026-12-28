namespace Fulfillment.Application.Features.Shipments.Commands.CancelShipmentByOrderId;

using System;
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

public sealed record CancelShipmentByOrderIdCommand(Guid OrderId, string? Reason)
    : IRequest<Result<CancelShipmentResponse>>;

public sealed class CancelShipmentByOrderIdCommandHandler(
    IFulfillmentDbContext dbContext,
    ICarrierResolver carrierResolver,
    IConcurrencyLockService? lockService = null)
    : IRequestHandler<CancelShipmentByOrderIdCommand, Result<CancelShipmentResponse>>
{
    public async Task<Result<CancelShipmentResponse>> Handle(CancelShipmentByOrderIdCommand command, CancellationToken cancellationToken)
    {
        using var _ = lockService != null
            ? await lockService.AcquireLockAsync($"shipment:order:{command.OrderId}", cancellationToken: cancellationToken)
            : null;

        var shipment = await dbContext.Shipments
            .Include(s => s.Warehouse)
            .Include(s => s.Carrier)
            .Include(s => s.Events)
            .FirstOrDefaultAsync(s => s.OrderId == command.OrderId, cancellationToken);

        if (shipment is null)
            return Error.NotFound("SHIPMENT_NOT_FOUND", $"Shipment for Order '{command.OrderId}' was not found.");

        var trackingCode = shipment.GhnOrderCode ?? shipment.TrackingNumber;
        if (shipment.Status == ShipmentStatus.Cancelled)
            return new CancelShipmentResponse(shipment.Id, trackingCode, true, "Shipment has already been cancelled.");

        if (shipment.Status is ShipmentStatus.Delivered or ShipmentStatus.Returned)
            return Error.Validation("SHIPMENT_CANNOT_BE_CANCELLED", $"Shipment in status '{shipment.Status}' cannot be cancelled.");

        if (!string.IsNullOrWhiteSpace(trackingCode))
        {
            var gateway = carrierResolver.Get(shipment.Carrier?.Code);
            var carrierResult = await gateway.CancelAsync(trackingCode, cancellationToken);
            if (!carrierResult.Success)
                return Error.Validation("CARRIER_CANCELLATION_FAILED", carrierResult.Message ?? "Failed to cancel shipment with the shipping carrier.");
        }

        shipment.Status = ShipmentStatus.Cancelled;
        shipment.UpdatedAt = DateTimeOffset.UtcNow;
        shipment.Events.Add(new ShipmentEvent
        {
            ShipmentId = shipment.Id,
            CarrierStatus = "cancelled",
            Status = ShipmentEventStatus.Cancelled,
            Description = string.IsNullOrWhiteSpace(command.Reason) ? "Shipment cancelled by seller/admin." : $"Shipment cancelled: {command.Reason.Trim()}",
            OccurredAt = DateTimeOffset.UtcNow,
            Reason = command.Reason?.Trim(),
            WarehouseName = shipment.Warehouse?.Name
        });

        await dbContext.SaveChangesAsync(cancellationToken);
        return new CancelShipmentResponse(shipment.Id, trackingCode, true, "Shipment cancelled successfully.");
    }
}

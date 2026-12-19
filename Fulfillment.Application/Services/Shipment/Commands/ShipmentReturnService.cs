namespace Fulfillment.Application.Services.Shipment;

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Interfaces;
using Fulfillment.Domain.Entities;
using Fulfillment.Domain.Enums;
using Microsoft.EntityFrameworkCore;

public sealed class ShipmentReturnService : IShipmentReturnService
{
    private readonly IFulfillmentDbContext _dbContext;
    private readonly IConcurrencyLockService? _lockService;

    public ShipmentReturnService(
        IFulfillmentDbContext dbContext,
        IConcurrencyLockService? lockService = null)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _lockService = lockService;
    }

    public async Task<Result<ConfirmReturnResponse>> ConfirmReturnAsync(
        Guid orderId,
        Guid currentUserId,
        bool isAdmin = false,
        CancellationToken cancellationToken = default)
    {
        using var _ = _lockService != null
            ? await _lockService.AcquireLockAsync($"shipment:order:{orderId}", cancellationToken: cancellationToken)
            : null;

        var shipment = await _dbContext.Shipments
            .Include(s => s.Items)
            .Include(s => s.Warehouse)
            .FirstOrDefaultAsync(s => s.OrderId == orderId || s.Id == orderId, cancellationToken);

        if (shipment is null)
            return Error.NotFound("SHIPMENT_NOT_FOUND", $"Shipment for Order '{orderId}' was not found.");

        var isOwner = isAdmin ||
                      (currentUserId != Guid.Empty &&
                       (shipment.Warehouse?.SellerId == currentUserId || shipment.CreatedBy == currentUserId));

        if (!isOwner)
        {
            return Error.Forbidden("FORBIDDEN", "You do not have permission to confirm return for this shipment.");
        }

        if (shipment.Status is not (ShipmentStatus.DeliveryFailed or ShipmentStatus.Returning or ShipmentStatus.Returned))
        {
            return Error.Conflict("SHIPMENT_NOT_RETURNING", "Shipment is not in a returnable state.");
        }

        var referenceIds = new[] { shipment.OrderId.ToString(), orderId.ToString() };
        var alreadyReturned = await _dbContext.InventoryLedgers
            .AnyAsync(l => l.ReferenceType == "ORDER_RETURN" && l.ReferenceId != null && referenceIds.Contains(l.ReferenceId), cancellationToken);

        if (alreadyReturned)
        {
            return new ConfirmReturnResponse(
                Success: true,
                Code: "ALREADY_RETURNED",
                Message: "Return has already been confirmed for this shipment.",
                Data: new ConfirmReturnData(orderId, 0));
        }

        int totalRestored = 0;
        foreach (var item in shipment.Items)
        {
            var invItem = await _dbContext.InventoryItems
                .FirstOrDefaultAsync(i => i.SkuId == item.SkuId && i.WarehouseId == shipment.WarehouseId, cancellationToken);

            if (invItem != null)
            {
                invItem.Adjust(item.Quantity);
                totalRestored += item.Quantity;

                var ledger = InventoryLedger.Create(
                    invItem.Id,
                    "RETURN",
                    item.Quantity,
                    referenceType: "ORDER_RETURN",
                    referenceId: shipment.OrderId.ToString(),
                    note: $"Restored stock from returned order '{shipment.OrderId}'.");

                _dbContext.InventoryLedgers.Add(ledger);
            }
        }

        shipment.UpdatedAt = DateTimeOffset.UtcNow;

        shipment.Events.Add(new ShipmentEvent
        {
            ShipmentId = shipment.Id,
            CarrierStatus = shipment.Status == ShipmentStatus.Returned ? "returned" : shipment.Status == ShipmentStatus.Returning ? "returning" : "delivery_fail",
            Status = shipment.Status == ShipmentStatus.Returned ? ShipmentEventStatus.Returned : shipment.Status == ShipmentStatus.Returning ? ShipmentEventStatus.Returning : ShipmentEventStatus.DeliveryFailed,
            Description = "Seller confirmed return delivery. Stock restored.",
            OccurredAt = DateTimeOffset.UtcNow,
            WarehouseName = shipment.Warehouse?.Name
        });

        await _dbContext.SaveChangesAsync(cancellationToken);

        return new ConfirmReturnResponse(
            Success: true,
            Code: "STOCK_RESTORED",
            Message: "Return confirmed successfully. Product stock has been restored to available inventory.",
            Data: new ConfirmReturnData(orderId, totalRestored));
    }
}

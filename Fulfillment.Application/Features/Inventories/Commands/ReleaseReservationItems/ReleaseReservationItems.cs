namespace Fulfillment.Application.Features.Inventories.Commands.ReleaseReservationItems;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Interfaces;
using Fulfillment.Application.Contracts.Inventory;
using Fulfillment.Domain.Enums;
using Fulfillment.Domain.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

public sealed record ReleaseReservationItemsCommand(string ReferenceId, ReleaseReservationItemsRequest Request)
    : IRequest<Result<ReleaseReservationResponse>>;

public sealed class ReleaseReservationItemsCommandHandler(
    IFulfillmentDbContext dbContext,
    IConcurrencyLockService? lockService = null)
    : IRequestHandler<ReleaseReservationItemsCommand, Result<ReleaseReservationResponse>>
{
    public async Task<Result<ReleaseReservationResponse>> Handle(ReleaseReservationItemsCommand command, CancellationToken cancellationToken)
    {
        var referenceId = command.ReferenceId;
        var request = command.Request;

        var lockKeys = request.Items.Select(i => $"inv:sku:{i.SkuId}")
            .Append($"inv:ref:{referenceId}");
        using var _ = lockService != null
            ? await lockService.AcquireLocksAsync(lockKeys, cancellationToken: cancellationToken)
            : null;

        var reservation = await dbContext.InventoryReservations
            .Include(r => r.ReservationItems)
            .FirstOrDefaultAsync(r => r.ReferenceId == referenceId, cancellationToken);

        if (reservation == null)
        {
            if (string.Equals(request.Reason, "PackageReturned", StringComparison.OrdinalIgnoreCase))
                return new ReleaseReservationResponse(referenceId, "ALREADY_RELEASED", 0);

            var commitMovementType = InventoryMovementType.Commit.ToString().ToUpperInvariant();
            var returnMovementType = InventoryMovementType.Return.ToString().ToUpperInvariant();
            var committedLedgers = await dbContext.InventoryLedgers
                .Where(l => l.ReferenceId == referenceId && l.MovementType == commitMovementType)
                .ToListAsync(cancellationToken);

            if (committedLedgers.Count == 0)
                return new ReleaseReservationResponse(referenceId, "ALREADY_RELEASED", 0);

            var skuIdsToRestore = request.Items.Select(i => i.SkuId).Distinct().ToList();
            var committedItems = await dbContext.InventoryItems
                .Where(i => skuIdsToRestore.Contains(i.SkuId))
                .ToListAsync(cancellationToken);
            var skuToCommittedItem = committedItems
                .GroupBy(i => i.SkuId)
                .ToDictionary(g => g.Key, g => g.First());

            var restoredLedgers = await dbContext.InventoryLedgers
                .Where(l => l.ReferenceId == referenceId &&
                            l.MovementType == returnMovementType &&
                            l.ReferenceType == "ORDER_CANCELLED_RESTORE")
                .ToListAsync(cancellationToken);

            var committedByItemId = committedLedgers
                .GroupBy(l => l.InventoryItemId)
                .ToDictionary(g => g.Key, g => g.Sum(x => Math.Abs(x.Quantity)));

            var restoredByItemId = restoredLedgers
                .GroupBy(l => l.InventoryItemId)
                .ToDictionary(g => g.Key, g => g.Sum(x => Math.Max(0, x.Quantity)));

            var restoredCount = 0;
            foreach (var reqItem in request.Items)
            {
                if (!skuToCommittedItem.TryGetValue(reqItem.SkuId, out var invItem))
                    continue;

                var committedQty = committedByItemId.GetValueOrDefault(invItem.Id, 0);
                var alreadyRestoredQty = restoredByItemId.GetValueOrDefault(invItem.Id, 0);
                var remainingRestorable = Math.Max(0, committedQty - alreadyRestoredQty);
                var qtyToRestore = Math.Min(reqItem.Quantity, remainingRestorable);
                if (qtyToRestore <= 0)
                    continue;

                invItem.RestoreCommitted(qtyToRestore);
                restoredByItemId[invItem.Id] = alreadyRestoredQty + qtyToRestore;
                restoredCount++;

                dbContext.InventoryLedgers.Add(InventoryLedger.Create(
                    invItem.Id,
                    returnMovementType,
                    qtyToRestore,
                    referenceType: "ORDER_CANCELLED_RESTORE",
                    referenceId: referenceId,
                    note: $"Restored {qtyToRestore} for cancelled order {referenceId} ({request.Reason})"));
            }

            if (restoredCount > 0)
            {
                await dbContext.SaveChangesAsync(cancellationToken);
                return new ReleaseReservationResponse(referenceId, "COMMITTED_STOCK_RESTORED", restoredCount);
            }

            return new ReleaseReservationResponse(referenceId, "ALREADY_RELEASED", 0);
        }

        var skuIds = request.Items.Select(i => i.SkuId).Distinct().ToList();
        var inventoryItems = await dbContext.InventoryItems
            .Where(i => skuIds.Contains(i.SkuId))
            .ToListAsync(cancellationToken);
        var skuToItemMap = inventoryItems.ToDictionary(i => i.SkuId);

        var releasedCount = 0;
        foreach (var reqItem in request.Items)
        {
            if (!skuToItemMap.TryGetValue(reqItem.SkuId, out var invItem))
                continue;

            var resItem = reservation.ReservationItems
                .FirstOrDefault(ri => ri.InventoryItemId == invItem.Id);
            if (resItem == null)
                continue;

            var qtyToRelease = Math.Min(resItem.Quantity, reqItem.Quantity);
            invItem.ReleaseHold(qtyToRelease);
            releasedCount++;

            if (resItem.Quantity <= qtyToRelease)
                dbContext.InventoryReservationItems.Remove(resItem);
            else
                resItem.Quantity -= qtyToRelease;
        }

        if (reservation.ReservationItems.All(ri => ri.Quantity <= 0))
            dbContext.InventoryReservations.Remove(reservation);

        await dbContext.SaveChangesAsync(cancellationToken);
        return new ReleaseReservationResponse(referenceId, "PARTIALLY_RELEASED", releasedCount);
    }
}

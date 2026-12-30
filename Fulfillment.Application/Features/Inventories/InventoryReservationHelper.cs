namespace Fulfillment.Application.Features.Inventories;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Interfaces;
using Fulfillment.Application.Contracts.Inventory;
using Fulfillment.Domain.Enums;
using Fulfillment.Domain.Entities;
using Microsoft.EntityFrameworkCore;

internal static class InventoryReservationHelper
{
    public static async Task<Dictionary<Guid, InventoryItem>> GetInventoryItemMapBySkuIdsAsync(
        IFulfillmentDbContext dbContext,
        IReadOnlyCollection<Guid> skuIds,
        CancellationToken cancellationToken)
    {
        var items = await dbContext.InventoryItems
            .Where(i => skuIds.Contains(i.SkuId))
            .ToListAsync(cancellationToken);

        return items
            .GroupBy(i => i.SkuId)
            .ToDictionary(g => g.Key, g => g.First());
    }

    public static async Task<InventoryReservationResponse?> TryGetCommittedReservationAsync(
        IFulfillmentDbContext dbContext,
        string referenceId,
        CancellationToken cancellationToken)
    {
        var commitMovementType = InventoryMovementType.Commit.ToString().ToUpperInvariant();
        var pastLedgers = await dbContext.InventoryLedgers
            .Where(l => l.ReferenceId == referenceId && l.MovementType == commitMovementType)
            .ToListAsync(cancellationToken);

        if (pastLedgers.Count == 0)
            return null;

        var pastItemIds = pastLedgers.Select(l => l.InventoryItemId).Distinct().ToList();
        var pastItems = await dbContext.InventoryItems
            .AsNoTracking()
            .Where(i => pastItemIds.Contains(i.Id))
            .ToDictionaryAsync(i => i.Id, i => i.SkuId, cancellationToken);

        return InventoryReservationResponse.FromCommittedLedgers(referenceId, pastLedgers, pastItems);
    }

    public static async Task ReleaseHoldItemsAsync(
        IFulfillmentDbContext dbContext,
        IEnumerable<InventoryReservationItem> reservationItems,
        CancellationToken cancellationToken)
    {
        var itemsList = reservationItems.ToList();
        if (itemsList.Count == 0)
            return;

        var itemIds = itemsList.Select(ri => ri.InventoryItemId).Distinct().ToList();
        var items = await dbContext.InventoryItems
            .Where(i => itemIds.Contains(i.Id))
            .ToListAsync(cancellationToken);

        var itemMap = items.ToDictionary(i => i.Id);
        foreach (var resItem in itemsList)
        {
            if (itemMap.TryGetValue(resItem.InventoryItemId, out var item))
                item.ReleaseHold(resItem.Quantity);
        }
    }

    public static async Task<InventoryReservationResponse> MapToReservationResponseAsync(
        IFulfillmentDbContext dbContext,
        InventoryReservation r,
        CancellationToken cancellationToken)
    {
        var itemIds = r.ReservationItems.Select(ri => ri.InventoryItemId).Distinct().ToList();
        var items = await dbContext.InventoryItems
            .AsNoTracking()
            .Where(i => itemIds.Contains(i.Id))
            .ToListAsync(cancellationToken);

        var idToSku = items.ToDictionary(i => i.Id, i => i.SkuId);
        return InventoryMapper.ToReservationResponse(r, idToSku);
    }
}

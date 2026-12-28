namespace Fulfillment.Application.Contracts.Inventory;

using System;
using System.Collections.Generic;
using System.Linq;
using Fulfillment.Domain.Entities;

internal sealed record AggregatedReservationItem(Guid SkuId, int Quantity);

internal static class InventoryMapper
{
    public static InventoryItemResponse ToResponse(InventoryItem item) =>
        new InventoryItemResponse(
            item.Id,
            item.SkuId,
            item.WarehouseId,
            item.TotalQuantity,
            item.ReservedQuantity,
            item.AvailableQuantity ?? item.TotalQuantity,
            item.UpdatedAt,
            item.SoldQuantity,
            item.MinStockThreshold,
            item.IsLowStockAlertEnabled,
            item.IsLowStock,
            item.LastMovementAt);

    public static AdjustInventoryResponse ToAdjustResponse(InventoryItem item, Guid ledgerId) =>
        new AdjustInventoryResponse(
            item.SkuId,
            item.TotalQuantity,
            item.ReservedQuantity,
            item.AvailableQuantity ?? 0,
            ledgerId);

    public static InventoryLedgerResponse ToLedgerResponse(
        InventoryLedger ledger,
        Guid skuId,
        Guid warehouseId,
        string? warehouseName) =>
        new InventoryLedgerResponse(
            ledger.Id,
            skuId,
            ledger.MovementType,
            ledger.Quantity,
            ledger.ReservationId,
            ledger.ReferenceType,
            ledger.ReferenceId,
            ledger.Note,
            ledger.CreatedAt,
            warehouseId,
            warehouseName);

    public static InventoryReservationResponse ToReservationResponse(
        InventoryReservation reservation,
        IReadOnlyDictionary<Guid, Guid> idToSku)
    {
        var itemResponses = reservation.ReservationItems
            .Select(ri => new InventoryReservationItemResponse(
                idToSku.TryGetValue(ri.InventoryItemId, out var sku) ? sku : Guid.Empty,
                ri.Quantity))
            .ToList();

        return new InventoryReservationResponse(
            reservation.Id,
            reservation.ReferenceId,
            reservation.ExpiresAt,
            reservation.CreatedAt,
            itemResponses);
    }

    public static List<AggregatedReservationItem> AggregateReservationItems(IReadOnlyList<ReserveInventoryItemRequest> items) =>
        [.. items
            .GroupBy(x => x.SkuId)
            .Select(g => new AggregatedReservationItem(g.Key, g.Sum(x => x.Quantity)))
            .OrderBy(x => x.SkuId)];

    public static List<InventoryReservationItem> HoldStockAndCreateReservationItems(
        Guid reservationId,
        IReadOnlyList<AggregatedReservationItem> requests,
        IReadOnlyDictionary<Guid, InventoryItem> itemMap)
    {
        var reservationItems = new List<InventoryReservationItem>(requests.Count);

        foreach (var req in requests)
        {
            var item = itemMap[req.SkuId];
            item.Hold(req.Quantity);

            reservationItems.Add(new InventoryReservationItem
            {
                Id = Guid.NewGuid(),
                ReservationId = reservationId,
                InventoryItemId = item.Id,
                Quantity = req.Quantity,
                CreatedAt = DateTimeOffset.UtcNow,
                UpdatedAt = DateTimeOffset.UtcNow
            });
        }

        return reservationItems;
    }
}

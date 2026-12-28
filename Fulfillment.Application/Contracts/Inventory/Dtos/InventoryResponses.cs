namespace Fulfillment.Application.Contracts.Inventory;

using System;
using System.Collections.Generic;
using System.Linq;
using Fulfillment.Application.Common.Models;
using Fulfillment.Domain.Entities;

public sealed record InventoryItemResponse(
    Guid Id,
    Guid SkuId,
    Guid WarehouseId,
    int TotalQuantity,
    int ReservedQuantity,
    int AvailableQuantity,
    DateTimeOffset UpdatedAt,
    int SoldQuantity = 0,
    int MinStockThreshold = 10,
    bool IsLowStockAlertEnabled = true,
    bool IsLowStock = false,
    DateTimeOffset? LastMovementAt = null);

public sealed record AdjustInventoryResponse(
    Guid SkuId,
    int TotalQuantity,
    int ReservedQuantity,
    int AvailableQuantity,
    Guid AdjustmentLedgerId);

public sealed record BatchAdjustInventoryResponse(
    Guid WarehouseId,
    int TotalItemsAdjusted,
    IReadOnlyList<AdjustInventoryResponse> Items);

public sealed record LowStockAlertItemResponse(
    Guid SkuId,
    Guid WarehouseId,
    int AvailableQuantity,
    int TotalQuantity,
    int ReservedQuantity,
    int MinStockThreshold,
    DateTimeOffset LastMovementAt);

public sealed record DeadStockAlertItemResponse(
    Guid SkuId,
    Guid WarehouseId,
    int AvailableQuantity,
    int TotalQuantity,
    DateTimeOffset LastMovementAt,
    int DaysWithoutMovement);

public sealed record InventoryAnalyticsSummaryResponse(
    int TotalItems,
    int TotalStockQuantity,
    int TotalAvailableQuantity,
    int TotalReservedQuantity,
    int TotalSoldQuantity,
    int LowStockCount,
    int DeadStockCount);

public sealed record InventoryAnalyticsResponse(
    InventoryAnalyticsSummaryResponse Summary,
    PagedData<InventoryItemResponse> Items);

public sealed record InventoryLedgerResponse(
    Guid Id,
    Guid SkuId,
    string MovementType,
    int Quantity,
    Guid? ReservationId,
    string? ReferenceType,
    string? ReferenceId,
    string? Note,
    DateTimeOffset CreatedAt,
    Guid? WarehouseId = null,
    string? WarehouseName = null);

public sealed record InventoryLedgerSummaryResponse(
    int TotalInboundQuantity,
    int TotalOutboundQuantity,
    int NetChange,
    int TotalTransactions);

public sealed record InventoryLedgerPagedResponse(
    InventoryLedgerSummaryResponse Summary,
    PagedData<InventoryLedgerResponse> Items);

public sealed record InventoryReservationItemResponse(
    Guid SkuId,
    int Quantity);

public sealed record InventoryReservationResponse(
    Guid Id,
    string ReferenceId,
    DateTimeOffset ExpiresAt,
    DateTimeOffset CreatedAt,
    IReadOnlyList<InventoryReservationItemResponse> Items)
{
    public static InventoryReservationResponse FromCommittedLedgers(
        string referenceId,
        IReadOnlyList<InventoryLedger> ledgers,
        IReadOnlyDictionary<Guid, Guid> itemIdToSkuMap)
    {
        var earliestLedger = ledgers.MinBy(l => l.CreatedAt);
        var committedAt = earliestLedger?.CreatedAt ?? DateTimeOffset.UtcNow;
        var reservationId = earliestLedger?.ReservationId ?? Guid.Empty;

        var items = ledgers
            .Select(l => new InventoryReservationItemResponse(
                itemIdToSkuMap.TryGetValue(l.InventoryItemId, out var sku) ? sku : Guid.Empty,
                l.Quantity))
            .ToList();

        return new InventoryReservationResponse(
            reservationId,
            referenceId,
            committedAt,
            committedAt,
            items);
    }

    public static InventoryReservationResponse AlreadyReleased(string referenceId) =>
        new(
            Guid.Empty,
            referenceId,
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow,
            Array.Empty<InventoryReservationItemResponse>());
}

public sealed record ReleaseReservationResponse(
    string ReferenceId,
    string Status,
    int ReleasedCount);

public sealed record BatchReleaseReservationsResponse(
    int ReleasedCount,
    int FailedCount);

public sealed record InventoryImportPreviewItem(
    int RowNumber,
    Guid? SkuId,
    string SkuCode,
    int Quantity,
    string? Note,
    bool IsValid,
    string? ErrorMessage);

public sealed record InventoryImportUnmatchedItem(
    int RowNumber,
    string RawSkuCode,
    int Quantity,
    string? Note,
    string Reason);

public sealed record InventoryImportPreviewResponse(
    Guid WarehouseId,
    int TotalRowsRead,
    IReadOnlyList<InventoryImportPreviewItem> ReadyToImportItems,
    IReadOnlyList<InventoryImportUnmatchedItem> UnmatchedNewItems);

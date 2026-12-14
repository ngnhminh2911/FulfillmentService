namespace Fulfillment.UnitTests;

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FluentAssertions;
using Fulfillment.Application.Services.Inventory;
using Fulfillment.Domain.Entities;
using Fulfillment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

public class InventoryPartialReleaseTests
{
    private AppDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options);
    }

    [Fact]
    public async Task ReleasePartialReservation_WhenCalled_ShouldReduceReservedStockForSpecificSku()
    {
        using var db = CreateDbContext();
        var sku1 = Guid.NewGuid();
        var sku2 = Guid.NewGuid();
        var warehouseId = Guid.NewGuid();

        var item1 = new InventoryItem { Id = Guid.NewGuid(), SkuId = sku1, WarehouseId = warehouseId, TotalQuantity = 10, ReservedQuantity = 0 };
        var item2 = new InventoryItem { Id = Guid.NewGuid(), SkuId = sku2, WarehouseId = warehouseId, TotalQuantity = 10, ReservedQuantity = 0 };
        db.InventoryItems.AddRange(item1, item2);
        await db.SaveChangesAsync();

        var service = new InventoryReservationService(db);

        var refId = "ORDER_TEST_001";
        await service.CreateReservationAsync(new CreateReservationRequest(
            refId,
            new List<ReserveInventoryItemRequest>
            {
                new(sku1, 3),
                new(sku2, 2)
            }));

        var releaseRequest = new ReleaseReservationItemsRequest(
            SubOrderId: Guid.NewGuid(),
            Reason: "SELLER_REJECTED",
            Items: new List<ReleaseReservationItem>
            {
                new(sku1, 3)
            });

        var result = (await service.ReleasePartialReservationAsync(refId, releaseRequest)).Value;

        result.Status.Should().Be("PARTIALLY_RELEASED");
        result.ReleasedCount.Should().Be(1);

        var refreshedItem1 = await db.InventoryItems.FindAsync(item1.Id);
        refreshedItem1!.ReservedQuantity.Should().Be(0);
        refreshedItem1.TotalQuantity.Should().Be(10);
        refreshedItem1.AvailableQuantity.Should().Be(10);

        var refreshedItem2 = await db.InventoryItems.FindAsync(item2.Id);
        refreshedItem2!.ReservedQuantity.Should().Be(2);
        refreshedItem2.TotalQuantity.Should().Be(8);
        refreshedItem2.AvailableQuantity.Should().Be(8);
    }

    [Fact]
    public async Task ReleasePartialReservation_WhenAlreadyReleased_ShouldReturnIdempotentOk()
    {
        using var db = CreateDbContext();
        var service = new InventoryReservationService(db);

        var releaseRequest = new ReleaseReservationItemsRequest(
            SubOrderId: Guid.NewGuid(),
            Reason: "SELLER_REJECTED",
            Items: new List<ReleaseReservationItem>
            {
                new(Guid.NewGuid(), 1)
            });

        var result = (await service.ReleasePartialReservationAsync("NON_EXISTING_REF", releaseRequest)).Value;

        result.Status.Should().Be("ALREADY_RELEASED");
        result.ReleasedCount.Should().Be(0);
    }

    [Fact]
    public async Task BatchReleaseReservations_WhenCalled_ShouldReleaseAllSpecifiedReferences()
    {
        using var db = CreateDbContext();
        var sku = Guid.NewGuid();
        var item = new InventoryItem { Id = Guid.NewGuid(), SkuId = sku, WarehouseId = Guid.NewGuid(), TotalQuantity = 10, ReservedQuantity = 0 };
        db.InventoryItems.Add(item);
        await db.SaveChangesAsync();

        var service = new InventoryReservationService(db);

        var ref1 = "ORDER_BATCH_1";
        var ref2 = "ORDER_BATCH_2";

        await service.CreateReservationAsync(new CreateReservationRequest(ref1, new List<ReserveInventoryItemRequest> { new(sku, 2) }));
        await service.CreateReservationAsync(new CreateReservationRequest(ref2, new List<ReserveInventoryItemRequest> { new(sku, 3) }));

        var refreshedBefore = await db.InventoryItems.FindAsync(item.Id);
        refreshedBefore!.ReservedQuantity.Should().Be(5);

        var batchRequest = new BatchReleaseReservationsRequest(
            new List<string> { ref1, ref2 },
            "PAYMENT_TIMEOUT");

        var result = (await service.BatchReleaseReservationsAsync(batchRequest)).Value;

        result.ReleasedCount.Should().Be(2);
        result.FailedCount.Should().Be(0);

        var refreshedAfter = await db.InventoryItems.FindAsync(item.Id);
        refreshedAfter!.ReservedQuantity.Should().Be(0);
        refreshedAfter.TotalQuantity.Should().Be(10);
        refreshedAfter.AvailableQuantity.Should().Be(10);
    }

    [Fact]
    public async Task ReleasePartialReservation_WhenAlreadyCommittedAndCancelled_ShouldRestoreTotalStockOnce()
    {
        using var db = CreateDbContext();
        var sku1 = Guid.NewGuid();
        var sku2 = Guid.NewGuid();
        var warehouseId = Guid.NewGuid();

        var item1 = InventoryItem.Create(sku1, warehouseId, 10);
        var item2 = InventoryItem.Create(sku2, warehouseId, 10);
        db.InventoryItems.AddRange(item1, item2);
        await db.SaveChangesAsync();

        var service = new InventoryReservationService(db);
        var orderId = Guid.NewGuid().ToString();

        // 1. Place order -> Hold reduces TotalQuantity and increases ReservedQuantity
        await service.CreateReservationAsync(new CreateReservationRequest(
            orderId,
            new List<ReserveInventoryItemRequest>
            {
                new(sku1, 3),
                new(sku2, 2)
            }));

        (await db.InventoryItems.FindAsync(item1.Id))!.TotalQuantity.Should().Be(7);
        (await db.InventoryItems.FindAsync(item1.Id))!.ReservedQuantity.Should().Be(3);

        // 2. Payment succeeds -> Commit keeps TotalQuantity at 7, clears ReservedQuantity, writes COMMIT ledger
        await service.CommitReservationAsync(orderId);

        var committed1 = await db.InventoryItems.FindAsync(item1.Id);
        committed1!.TotalQuantity.Should().Be(7);
        committed1.ReservedQuantity.Should().Be(0);
        committed1.SoldQuantity.Should().Be(3);

        // 3. Buyer cancels SubOrder 1 (sku1) -> restores sku1 back to 10 without touching sku2
        var releaseReq = new ReleaseReservationItemsRequest(
            SubOrderId: null,
            Reason: "BuyerCancelledSubOrder",
            Items: new List<ReleaseReservationItem> { new(sku1, 3) });

        var firstRelease = (await service.ReleasePartialReservationAsync(orderId, releaseReq)).Value;
        firstRelease.Status.Should().Be("COMMITTED_STOCK_RESTORED");
        firstRelease.ReleasedCount.Should().Be(1);

        var restored1 = await db.InventoryItems.FindAsync(item1.Id);
        restored1!.TotalQuantity.Should().Be(10);
        restored1.AvailableQuantity.Should().Be(10);
        restored1.ReservedQuantity.Should().Be(0);
        restored1.SoldQuantity.Should().Be(0);

        var untouched2 = await db.InventoryItems.FindAsync(item2.Id);
        untouched2!.TotalQuantity.Should().Be(8);
        untouched2.SoldQuantity.Should().Be(2);

        // 4. Idempotency: retrying cancel does not double-credit stock
        var secondRelease = (await service.ReleasePartialReservationAsync(orderId, releaseReq)).Value;
        secondRelease.Status.Should().Be("ALREADY_RELEASED");
        secondRelease.ReleasedCount.Should().Be(0);
        (await db.InventoryItems.FindAsync(item1.Id))!.TotalQuantity.Should().Be(10);
    }
}

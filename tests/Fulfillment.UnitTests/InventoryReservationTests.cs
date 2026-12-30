namespace Fulfillment.UnitTests;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using Fulfillment.Application.Features.Inventories.Commands.AutoExpireReservations;
using Fulfillment.Application.Features.Inventories.Commands.CommitReservation;
using Fulfillment.Application.Features.Inventories.Commands.CreateReservation;
using Fulfillment.Application.Features.Inventories.Commands.ReleaseReservation;
using Fulfillment.Application.Contracts.Inventory;
using Fulfillment.Domain.Constants;
using Fulfillment.Domain.Enums;
using Fulfillment.Domain.Entities;
using Fulfillment.Domain.Exceptions;
using Fulfillment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

public class InventoryReservationTests : IDisposable
{
    private readonly AppDbContext _dbContext;
    private readonly CreateReservationCommandHandler _createHandler;
    private readonly CommitReservationCommandHandler _commitHandler;
    private readonly ReleaseReservationCommandHandler _releaseHandler;
    private readonly AutoExpireReservationsCommandHandler _expireHandler;
    private readonly Guid _warehouseId = Guid.NewGuid();
    private readonly Guid _sku1 = Guid.NewGuid();
    private readonly Guid _sku2 = Guid.NewGuid();

    public InventoryReservationTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        _dbContext = new AppDbContext(options);
        _createHandler = new CreateReservationCommandHandler(_dbContext);
        _commitHandler = new CommitReservationCommandHandler(_dbContext);
        _releaseHandler = new ReleaseReservationCommandHandler(_dbContext);
        _expireHandler = new AutoExpireReservationsCommandHandler(_dbContext);

        _dbContext.InventoryItems.AddRange(
            InventoryItem.Create(_sku1, _warehouseId, 10),
            InventoryItem.Create(_sku2, _warehouseId, 5));
        _dbContext.SaveChanges();
    }

    public void Dispose() => _dbContext.Dispose();

    [Fact]
    public async Task CreateReservation_WhenStockSufficient_ShouldHoldQuantity_WithoutWritingLedger()
    {
        var request = new CreateReservationRequest("ORD-001", new List<ReserveInventoryItemRequest> { new(_sku1, 3), new(_sku2, 2) }, HoldMinutes: 15);
        var result = await _createHandler.Handle(new(request), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.ReferenceId.Should().Be("ORD-001");
        result.Value.Id.Should().NotBeEmpty();
        result.Value.Items.Should().HaveCount(2);

        var item1 = await _dbContext.InventoryItems.FirstAsync(i => i.SkuId == _sku1);
        item1.TotalQuantity.Should().Be(7);
        item1.ReservedQuantity.Should().Be(3);
        item1.AvailableQuantity.Should().Be(7);

        var item2 = await _dbContext.InventoryItems.FirstAsync(i => i.SkuId == _sku2);
        item2.TotalQuantity.Should().Be(3);
        item2.ReservedQuantity.Should().Be(2);
        item2.AvailableQuantity.Should().Be(3);

        (await _dbContext.InventoryLedgers.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task CreateReservation_WhenRequestHasDuplicateSkus_ShouldAggregateQuantitiesCorrectly()
    {
        var request = new CreateReservationRequest("ORD-DUP-SKU", new List<ReserveInventoryItemRequest> { new(_sku1, 2), new(_sku1, 3) });
        var response = (await _createHandler.Handle(new(request), default)).Value;

        response.Items.Should().HaveCount(1);
        response.Items[0].SkuId.Should().Be(_sku1);
        response.Items[0].Quantity.Should().Be(5);

        var item = await _dbContext.InventoryItems.FirstAsync(i => i.SkuId == _sku1);
        item.TotalQuantity.Should().Be(5);
        item.ReservedQuantity.Should().Be(5);
        item.AvailableQuantity.Should().Be(5);
    }

    [Fact]
    public async Task CreateReservation_WhenBatchHasErrors_ShouldCollectAllFailuresAndReturnError()
    {
        var fakeSku = Guid.NewGuid();
        var request = new CreateReservationRequest("ORD-FAIL", new List<ReserveInventoryItemRequest> { new(_sku1, 20), new(fakeSku, 2) });
        var result = await _createHandler.Handle(new(request), default);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("INSUFFICIENT_INVENTORY");
        var failures = (IReadOnlyList<ReservationItemFailure>)result.Error.Extensions!["items"]!;
        failures.Should().HaveCount(2);

        failures.First(f => f.SkuId == _sku1).ErrorCode.Should().Be(ReservationItemErrorCodes.InsufficientStock);
        failures.First(f => f.SkuId == fakeSku).ErrorCode.Should().Be(ReservationItemErrorCodes.SkuNotFound);
        (await _dbContext.InventoryItems.FirstAsync(i => i.SkuId == _sku1)).ReservedQuantity.Should().Be(0);
    }

    [Fact]
    public async Task CommitReservation_WhenValid_ShouldDeductTotalStock_WriteCommitLedger_AndRemoveFromReservations()
    {
        await _createHandler.Handle(new(new CreateReservationRequest("ORD-COMMIT-1", new List<ReserveInventoryItemRequest> { new(_sku1, 4) })), default);
        var commitResponse = (await _commitHandler.Handle(new("ORD-COMMIT-1"), default)).Value;

        commitResponse.Id.Should().NotBeEmpty();
        commitResponse.Items.Should().HaveCount(1);

        var item = await _dbContext.InventoryItems.FirstAsync(i => i.SkuId == _sku1);
        item.TotalQuantity.Should().Be(6);
        item.ReservedQuantity.Should().Be(0);
        item.SoldQuantity.Should().Be(4);

        var ledgers = await _dbContext.InventoryLedgers.Where(l => l.ReferenceId == "ORD-COMMIT-1").ToListAsync();
        ledgers.Should().ContainSingle();
        ledgers[0].MovementType.Should().Be(InventoryMovementType.Commit.ToString().ToUpperInvariant());
        ledgers[0].Quantity.Should().Be(4);
        (await _dbContext.InventoryReservations.FirstOrDefaultAsync(r => r.ReferenceId == "ORD-COMMIT-1")).Should().BeNull();
    }

    [Fact]
    public async Task CommitReservation_WhenRetried_ShouldBeIdempotentAndReturnPastCommitInfoFromLedger()
    {
        await _createHandler.Handle(new(new CreateReservationRequest("ORD-IDEMPOTENT", new List<ReserveInventoryItemRequest> { new(_sku1, 3) })), default);
        var firstCommit = (await _commitHandler.Handle(new("ORD-IDEMPOTENT"), default)).Value;
        var secondCommit = (await _commitHandler.Handle(new("ORD-IDEMPOTENT"), default)).Value;

        secondCommit.CreatedAt.Should().Be(firstCommit.CreatedAt);
        secondCommit.Items.Should().ContainSingle(i => i.SkuId == _sku1 && i.Quantity == 3);
        (await _dbContext.InventoryItems.FirstAsync(i => i.SkuId == _sku1)).TotalQuantity.Should().Be(7);
        (await _dbContext.InventoryLedgers.CountAsync(l => l.ReferenceId == "ORD-IDEMPOTENT")).Should().Be(1);
    }

    [Fact]
    public async Task ReleaseReservation_WhenActive_ShouldReleaseHoldAndRemoveFromReservations()
    {
        await _createHandler.Handle(new(new CreateReservationRequest("ORD-RELEASE-1", new List<ReserveInventoryItemRequest> { new(_sku1, 5) })), default);
        var response = (await _releaseHandler.Handle(new("ORD-RELEASE-1", "User cancelled checkout"), default)).Value;

        response.ReferenceId.Should().Be("ORD-RELEASE-1");
        var item = await _dbContext.InventoryItems.FirstAsync(i => i.SkuId == _sku1);
        item.TotalQuantity.Should().Be(10);
        item.ReservedQuantity.Should().Be(0);
        (await _dbContext.InventoryReservations.FirstOrDefaultAsync(r => r.ReferenceId == "ORD-RELEASE-1")).Should().BeNull();
        (await _dbContext.InventoryLedgers.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task ReleaseReservation_WhenAlreadyCommitted_ShouldReturn409Conflict()
    {
        await _createHandler.Handle(new(new CreateReservationRequest("ORD-ALREADY-COMMITTED", new List<ReserveInventoryItemRequest> { new(_sku1, 2) })), default);
        await _commitHandler.Handle(new("ORD-ALREADY-COMMITTED"), default);

        var result = await _releaseHandler.Handle(new("ORD-ALREADY-COMMITTED", null), default);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("RESERVATION_ALREADY_COMMITTED");
        result.Error.StatusCode.Should().Be(409);
        result.Error.Extensions!["referenceId"].Should().Be("ORD-ALREADY-COMMITTED");
        result.Error.Extensions["reservation"].Should().NotBeNull();
    }

    [Fact]
    public async Task AutoExpireReservations_WhenStale_ShouldReleaseHoldsAndCleanUp()
    {
        var staleReservation = InventoryReservation.Create("ORD-STALE", holdMinutes: 1);
        staleReservation.ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-5);
        var item = await _dbContext.InventoryItems.FirstAsync(i => i.SkuId == _sku1);
        item.Hold(3);
        staleReservation.ReservationItems.Add(new InventoryReservationItem
        {
            ReservationId = staleReservation.Id,
            InventoryItemId = item.Id,
            Quantity = 3
        });
        _dbContext.InventoryReservations.Add(staleReservation);
        await _dbContext.SaveChangesAsync();

        var expiredCount = (await _expireHandler.Handle(new(), default)).Value;

        expiredCount.Should().Be(1);
        var itemAfter = await _dbContext.InventoryItems.FirstAsync(i => i.SkuId == _sku1);
        itemAfter.TotalQuantity.Should().Be(10);
        itemAfter.ReservedQuantity.Should().Be(0);
        (await _dbContext.InventoryReservations.FirstOrDefaultAsync(r => r.ReferenceId == "ORD-STALE")).Should().BeNull();
    }
}

namespace Fulfillment.UnitTests;

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FluentAssertions;
using Fulfillment.Application.Features.Inventories.Commands.UpdateStockThreshold;
using Fulfillment.Application.Features.Inventories.Queries.GetDeadStockAlerts;
using Fulfillment.Application.Features.Inventories.Queries.GetLowStockAlerts;
using Fulfillment.Application.Contracts.Inventory;
using Fulfillment.Domain.Entities;
using Fulfillment.Infrastructure.AI;
using Fulfillment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

public class InventoryAnalyticsAndImportTests : IDisposable
{
    private readonly AppDbContext _dbContext;
    private readonly UpdateStockThresholdCommandHandler _thresholdHandler;
    private readonly GetLowStockAlertsQueryHandler _lowStockHandler;
    private readonly GetDeadStockAlertsQueryHandler _deadStockHandler;
    private readonly Guid _warehouseId = Guid.NewGuid();
    private readonly Guid _sellerId = Guid.NewGuid();

    public InventoryAnalyticsAndImportTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        _dbContext = new AppDbContext(options);
        _dbContext.Warehouses.Add(new Warehouse
        {
            Id = _warehouseId,
            SellerId = _sellerId,
            Code = "WH_ANALYTICS_TEST",
            Name = "Analytics Test Warehouse",
            IsActive = true
        });

        _dbContext.InventoryItems.AddRange(
            new InventoryItem
            {
                Id = Guid.NewGuid(),
                WarehouseId = _warehouseId,
                SkuId = Guid.Parse("11111111-1111-1111-1111-111111111111"),
                TotalQuantity = 90,
                ReservedQuantity = 10,
                AvailableQuantity = 90,
                SoldQuantity = 20,
                MinStockThreshold = 15,
                IsLowStockAlertEnabled = true,
                LastMovementAt = DateTimeOffset.UtcNow.AddDays(-5)
            },
            new InventoryItem
            {
                Id = Guid.NewGuid(),
                WarehouseId = _warehouseId,
                SkuId = Guid.Parse("22222222-2222-2222-2222-222222222222"),
                TotalQuantity = 5,
                ReservedQuantity = 0,
                SoldQuantity = 0,
                MinStockThreshold = 10,
                IsLowStockAlertEnabled = true,
                LastMovementAt = DateTimeOffset.UtcNow.AddDays(-40)
            },
            new InventoryItem
            {
                Id = Guid.NewGuid(),
                WarehouseId = _warehouseId,
                SkuId = Guid.Parse("33333333-3333-3333-3333-333333333333"),
                TotalQuantity = 0,
                ReservedQuantity = 0,
                SoldQuantity = 50,
                MinStockThreshold = 10,
                IsLowStockAlertEnabled = false,
                LastMovementAt = DateTimeOffset.UtcNow.AddDays(-1)
            });

        _dbContext.SaveChanges();
        _thresholdHandler = new UpdateStockThresholdCommandHandler(_dbContext);
        _lowStockHandler = new GetLowStockAlertsQueryHandler(_dbContext);
        _deadStockHandler = new GetDeadStockAlertsQueryHandler(_dbContext);
    }

    public void Dispose() => _dbContext.Dispose();

    [Fact]
    public async Task GetLowStockAlerts_ShouldReturnOnlyEnabledItemsBelowThreshold()
    {
        var alerts = (await _lowStockHandler.Handle(new(_warehouseId, _sellerId, IsAdmin: false), default)).Value;
        alerts.Should().ContainSingle();
        alerts[0].SkuId.Should().Be(Guid.Parse("22222222-2222-2222-2222-222222222222"));
        alerts[0].AvailableQuantity.Should().Be(5);
        alerts[0].MinStockThreshold.Should().Be(10);
    }

    [Fact]
    public async Task GetDeadStockAlerts_ShouldReturnActiveItemsWithoutMovementBeyondCutoff()
    {
        var deadStock = (await _deadStockHandler.Handle(new(_warehouseId, 30, _sellerId, IsAdmin: false), default)).Value;
        deadStock.Should().ContainSingle();
        deadStock[0].SkuId.Should().Be(Guid.Parse("22222222-2222-2222-2222-222222222222"));
        deadStock[0].DaysWithoutMovement.Should().BeGreaterThanOrEqualTo(39);
    }

    [Fact]
    public async Task UpdateThreshold_WhenValid_ShouldPersistNewThresholdAndFlag()
    {
        var targetSku = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var result = (await _thresholdHandler.Handle(new(targetSku, new UpdateStockThresholdRequest(50, true), _sellerId, IsAdmin: false), default)).Value;

        result.MinStockThreshold.Should().Be(50);
        result.IsLowStockAlertEnabled.Should().BeTrue();
        var entity = await _dbContext.InventoryItems.FirstAsync(i => i.SkuId == targetSku);
        entity.MinStockThreshold.Should().Be(50);
        entity.IsLowStockAlertEnabled.Should().BeTrue();
    }

    [Fact]
    public void HeuristicInference_ShouldDetectColumnsCorrectly()
    {
        var sampleRows = new List<IReadOnlyList<string>>
        {
            new List<string> { "STT", "Mã SKU", "Số lượng", "Ghi chú" },
            new List<string> { "1", "SKU-001", "10", "Nhap hang" }
        };

        var result = GeminiSchemaInferenceService.InferSchemaHeuristically(sampleRows);
        result.HeaderRowIndex.Should().Be(0);
        result.SkuColIndex.Should().Be(1);
        result.QuantityColIndex.Should().Be(2);
        result.NoteColIndex.Should().Be(3);
        result.Mode.Should().Be("SINGLE_QTY_COL");
    }
}

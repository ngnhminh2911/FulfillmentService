namespace Fulfillment.UnitTests;

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using FluentAssertions;
using Fulfillment.Application.Features.Inventories.Commands.AdjustInventory;
using Fulfillment.Application.Features.Inventories.Commands.DeclareInventory;
using Fulfillment.Application.Features.Inventories.Queries.GetInventoryBySkuId;
using Fulfillment.Application.Features.Inventories.Queries.GetInventoryBySkus;
using Fulfillment.Application.Contracts.Inventory;
using Fulfillment.Domain.Enums;
using Fulfillment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

public class InventoryItemTests : IDisposable
{
    private readonly AppDbContext _dbContext;
    private readonly DeclareInventoryCommandHandler _declareHandler;
    private readonly AdjustInventoryCommandHandler _adjustHandler;
    private readonly GetInventoryBySkuIdQueryHandler _getBySkuHandler;
    private readonly GetInventoryBySkusQueryHandler _getBySkusHandler;
    private readonly Guid _warehouseId = Guid.NewGuid();

    public InventoryItemTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        _dbContext = new AppDbContext(options);
        _dbContext.Warehouses.Add(new Fulfillment.Domain.Entities.Warehouse
        {
            Id = _warehouseId,
            Code = "WH_DEFAULT",
            Name = "Default Warehouse",
            IsActive = true
        });
        _dbContext.SaveChanges();

        _declareHandler = new DeclareInventoryCommandHandler(_dbContext);
        _adjustHandler = new AdjustInventoryCommandHandler(_dbContext);
        _getBySkuHandler = new GetInventoryBySkuIdQueryHandler(_dbContext);
        _getBySkusHandler = new GetInventoryBySkusQueryHandler(_dbContext);
    }

    public void Dispose() => _dbContext.Dispose();

    [Fact]
    public async Task DeclareInventory_WhenValid_ShouldCreateItemAndInitialLedger()
    {
        var skuId = Guid.NewGuid();
        var result = await _declareHandler.Handle(new(new DeclareInventoryRequest(skuId, _warehouseId, 50, "Initial declaration")), default);

        result.IsSuccess.Should().BeTrue();
        var response = result.Value;
        response.SkuId.Should().Be(skuId);
        response.TotalQuantity.Should().Be(50);
        response.AvailableQuantity.Should().Be(50);
        response.ReservedQuantity.Should().Be(0);

        var ledger = await _dbContext.InventoryLedgers.FirstOrDefaultAsync(l => l.InventoryItemId == response.Id);
        ledger.Should().NotBeNull();
        ledger!.MovementType.Should().Be("INITIAL");
        ledger.Quantity.Should().Be(50);
    }

    [Fact]
    public async Task DeclareInventory_WhenAlreadyDeclared_ShouldReturnExistingItem()
    {
        var skuId = Guid.NewGuid();
        var request = new DeclareInventoryRequest(skuId, _warehouseId, 50, "First declaration");
        var firstResponse = (await _declareHandler.Handle(new(request), default)).Value;
        var secondResponse = (await _declareHandler.Handle(new(request), default)).Value;

        secondResponse.Id.Should().Be(firstResponse.Id);
        secondResponse.TotalQuantity.Should().Be(50);
    }

    [Fact]
    public async Task AdjustInventory_Intake_ShouldIncreaseQuantityAndWriteLedger()
    {
        var skuId = Guid.NewGuid();
        await _declareHandler.Handle(new(new DeclareInventoryRequest(skuId, _warehouseId, 30)), default);

        var response = (await _adjustHandler.Handle(new(new AdjustInventoryRequest(skuId, InventoryAdjustmentType.Intake, 20, "Restock batch"), Guid.Empty, true), default)).Value;

        response.TotalQuantity.Should().Be(50);
        response.AvailableQuantity.Should().Be(50);

        var ledger = await _dbContext.InventoryLedgers.FirstOrDefaultAsync(l => l.Id == response.AdjustmentLedgerId);
        ledger.Should().NotBeNull();
        ledger!.MovementType.Should().Be("INTAKE");
        ledger.Quantity.Should().Be(20);
        ledger.Note.Should().Be("Restock batch");
    }

    [Fact]
    public async Task AdjustInventory_WhenResultAvailableNegative_ShouldFail()
    {
        var skuId = Guid.NewGuid();
        var declared = (await _declareHandler.Handle(new(new DeclareInventoryRequest(skuId, _warehouseId, 10)), default)).Value;

        var item = await _dbContext.InventoryItems.FirstAsync(i => i.Id == declared.Id);
        item.Hold(8);
        await _dbContext.SaveChangesAsync();

        var result = await _adjustHandler.Handle(new(new AdjustInventoryRequest(skuId, InventoryAdjustmentType.Adjust, -5, "Damaged items"), Guid.Empty, true), default);
        result.IsFailure.Should().BeTrue();
    }

    [Fact]
    public async Task GetBySkuId_WhenNotFound_ShouldReturn404()
    {
        var result = await _getBySkuHandler.Handle(new(Guid.NewGuid()), default);
        result.IsFailure.Should().BeTrue();
        result.Error.StatusCode.Should().Be(404);
    }

    [Fact]
    public async Task GetByListSku_ShouldReturnOnlyExistingItems()
    {
        var sku1 = Guid.NewGuid();
        var sku2 = Guid.NewGuid();
        await _declareHandler.Handle(new(new DeclareInventoryRequest(sku1, _warehouseId, 10)), default);
        await _declareHandler.Handle(new(new DeclareInventoryRequest(sku2, _warehouseId, 20)), default);

        var list = (await _getBySkusHandler.Handle(new(new List<Guid> { sku1, sku2, Guid.NewGuid() }), default)).Value;
        list.Should().HaveCount(2);
        list.Should().Contain(i => i.SkuId == sku1);
        list.Should().Contain(i => i.SkuId == sku2);
    }

    [Fact]
    public async Task AdjustInventory_WhenSkuNotInitialized_ShouldReturnSkuNotInitialized()
    {
        var result = await _adjustHandler.Handle(new(new AdjustInventoryRequest(Guid.NewGuid(), InventoryAdjustmentType.Intake, 10, "Restock", _warehouseId), Guid.Empty, true), default);
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("SKU_NOT_INITIALIZED");
    }

    [Theory]
    [InlineData("{\"skuId\":\"3fa85f64-5717-4562-b3fc-2c963f66afa6\",\"type\":1,\"quantity\":10}", InventoryAdjustmentType.Intake)]
    [InlineData("{\"skuId\":\"3fa85f64-5717-4562-b3fc-2c963f66afa6\",\"type\":2,\"quantity\":-5}", InventoryAdjustmentType.Adjust)]
    [InlineData("{\"skuId\":\"3fa85f64-5717-4562-b3fc-2c963f66afa6\",\"type\":\"Intake\",\"quantity\":10}", InventoryAdjustmentType.Intake)]
    [InlineData("{\"skuId\":\"3fa85f64-5717-4562-b3fc-2c963f66afa6\",\"type\":\"Adjust\",\"quantity\":-5}", InventoryAdjustmentType.Adjust)]
    [InlineData("{\"skuId\":\"3fa85f64-5717-4562-b3fc-2c963f66afa6\",\"type\":\"1\",\"quantity\":10}", InventoryAdjustmentType.Intake)]
    [InlineData("{\"skuId\":\"3fa85f64-5717-4562-b3fc-2c963f66afa6\",\"type\":\"2\",\"quantity\":-5}", InventoryAdjustmentType.Adjust)]
    public void AdjustInventoryRequest_DeserializesBothNumberAndStringEnumCorrectly(string json, InventoryAdjustmentType expectedType)
    {
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        var request = JsonSerializer.Deserialize<AdjustInventoryRequest>(json, options);
        request!.Type.Should().Be(expectedType);
    }

    [Theory]
    [InlineData("{\"skuId\":\"3fa85f64-5717-4562-b3fc-2c963f66afa6\",\"type\":3,\"quantity\":10}")]
    [InlineData("{\"skuId\":\"3fa85f64-5717-4562-b3fc-2c963f66afa6\",\"type\":\"InvalidType\",\"quantity\":10}")]
    public void AdjustInventoryRequest_ThrowsOnInvalidTypeValue(string json)
    {
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        var act = () => JsonSerializer.Deserialize<AdjustInventoryRequest>(json, options);
        act.Should().Throw<JsonException>();
    }
}

namespace Fulfillment.UnitTests;

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Fulfillment.Application.Exceptions;
using Fulfillment.Application.Interfaces.Shipping;
using Fulfillment.Application.Contracts.Shipment;
using Fulfillment.Application.Contracts.Shipping;
using Fulfillment.Domain.Entities;
using Fulfillment.Domain.Enums;
using Fulfillment.Domain.Exceptions;
using Fulfillment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

public class ShipmentServiceTests
{
    private AppDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options);
    }

    private sealed class FakeCarrierGateway : ICarrierGateway
    {
        public string Code => "GHN";
        public int CreateCalls { get; private set; }
        public CarrierCreateShipmentResult? ExistingByClientCode { get; set; }

        public Task<CarrierFeeCalculationResult> CalculateFeeAsync(CarrierFeeCalculationRequest request, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new CarrierFeeCalculationResult(
                TotalFee: 28000m,
                ExpectedDeliveryTime: DateTimeOffset.UtcNow.AddDays(2),
                ServiceCode: "GHN_STANDARD"));
        }

        public Task<CarrierCreateShipmentResult?> FindByClientOrderCodeAsync(string clientOrderCode, int? shopId = null, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(ExistingByClientCode);
        }

        public Task<CarrierCreateShipmentResult> CreateShipmentAsync(CarrierCreateShipmentRequest request, CancellationToken cancellationToken = default)
        {
            CreateCalls++;
            return Task.FromResult(new CarrierCreateShipmentResult(
                TrackingCode: "GHN_TEST_123456",
                ShippingFee: 28000m,
                ExpectedDeliveryTime: DateTimeOffset.UtcNow.AddDays(2),
                InitialStatus: ShipmentStatus.ReadyToPick,
                LabelUrl: "https://labels.ghn.vn/GHN_TEST_123456.pdf"));
        }

        public Task<CarrierStatusResult> GetStatusAsync(string trackingCode, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new CarrierStatusResult(
                TrackingCode: trackingCode,
                Status: ShipmentStatus.InTransit,
                RawStatus: "delivering",
                Description: "In delivery",
                UpdatedAt: DateTimeOffset.UtcNow));
        }

        public Task<CarrierCancelResult> CancelAsync(string trackingCode, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new CarrierCancelResult(trackingCode, true, "Success"));
        }

        public Task<string?> GetPrintTokenAsync(string trackingCode, CancellationToken cancellationToken = default)
        {
            return Task.FromResult<string?>("mock_ghn_print_token");
        }

        public ShipmentStatus MapStatus(string rawCarrierStatus) => ShipmentStatus.ReadyToPick;
    }

    private sealed class FakeCarrierResolver : ICarrierResolver
    {
        private readonly ICarrierGateway _carrier;
        public FakeCarrierResolver(ICarrierGateway carrier) => _carrier = carrier;
        public ICarrierGateway Get(string? carrierCode = null) => _carrier;
    }

    [Fact]
    public async Task CalculateShippingFeeAsync_ShouldDynamicallyResolveSellerWarehouse_AndCalculateFee()
    {
        // Arrange
        using var db = CreateDbContext();
        var sellerId = Guid.NewGuid();
        var warehouse = new Warehouse
        {
            Id = Guid.NewGuid(),
            SellerId = sellerId,
            Code = "WH_SELLER_01",
            ProvinceId = 202, DistrictId = 1442, WardCode = "20101",
            Name = "Seller Dedicated Warehouse",
            Address = "123 Nguyen Hue, Q1, HCM",
            IsActive = true
        };
        db.Warehouses.Add(warehouse);
        await db.SaveChangesAsync();

        var fakeCarrier = new FakeCarrierGateway();
        var resolver = new FakeCarrierResolver(fakeCarrier);
        var service = new Fulfillment.Application.Features.Shipping.Queries.CalculateShippingQuote.CalculateShippingQuoteQueryHandler(db, resolver);

        var request = new ShopShippingQuoteRequest(
            SellerId: sellerId,
            FromDistrictId: 1442,
            ToDistrictId: 1450,
            ToWardCode: "20804",
            WeightInGrams: 500,
            Items: new List<ShippingQuoteItem>
            {
                new(Guid.NewGuid(), 1, 500)
            });

        // Act
        var result = await service.Handle(new(request), default);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Fee.Should().Be(28000m);
        result.Value.IsEstimatedFallback.Should().BeFalse();
        result.Value.ServiceName.Should().Be("GHN_STANDARD");
    }

    private sealed class TokenlessCarrierGateway : ICarrierGateway
    {
        public string Code => "GHN";

        public Task<CarrierFeeCalculationResult> CalculateFeeAsync(CarrierFeeCalculationRequest request, CancellationToken cancellationToken = default) =>
            throw new CarrierIntegrationException("GHN API token is not configured.", "GHN", "MISSING_TOKEN");

        public Task<CarrierCreateShipmentResult> CreateShipmentAsync(CarrierCreateShipmentRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<CarrierStatusResult> GetStatusAsync(string trackingCode, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<CarrierCancelResult> CancelAsync(string trackingCode, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<string?> GetPrintTokenAsync(string trackingCode, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public ShipmentStatus MapStatus(string rawCarrierStatus) => ShipmentStatus.ReadyToPick;
    }

    private static ShopShippingQuoteRequest QuoteRequest(Guid sellerId, int weight) =>
        new(sellerId, FromDistrictId: 1442, ToDistrictId: 1450, ToWardCode: "20804", WeightInGrams: weight);

    [Fact]
    public async Task CalculateShippingFeeAsync_WithoutCarrierToken_FailsByDefault()
    {
        using var db = CreateDbContext();
        var service = new Fulfillment.Application.Features.Shipping.Queries.CalculateShippingQuote.CalculateShippingQuoteQueryHandler(db, new FakeCarrierResolver(new TokenlessCarrierGateway()));

        var result = await service.Handle(new(QuoteRequest(Guid.NewGuid(), 500)), default);

        // Not the buyer's address: the carrier has no credentials here, so it is a 503 of its own.
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("SHIPPING_CARRIER_NOT_CONFIGURED");
        result.Error.StatusCode.Should().Be(503);
    }

    private sealed class FailingCarrierGateway(Exception failure) : ICarrierGateway
    {
        public string Code => "GHN";

        public Task<CarrierFeeCalculationResult> CalculateFeeAsync(CarrierFeeCalculationRequest request, CancellationToken cancellationToken = default) =>
            throw failure;

        public Task<CarrierCreateShipmentResult> CreateShipmentAsync(CarrierCreateShipmentRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<CarrierStatusResult> GetStatusAsync(string trackingCode, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<CarrierCancelResult> CancelAsync(string trackingCode, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<string?> GetPrintTokenAsync(string trackingCode, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public ShipmentStatus MapStatus(string rawCarrierStatus) => ShipmentStatus.ReadyToPick;
    }

    [Theory]
    [InlineData("integration", "MISSING_TOKEN", "SHIPPING_CARRIER_NOT_CONFIGURED", 503)]
    [InlineData("integration", "Unauthorized", "SHIPPING_CARRIER_NOT_CONFIGURED", 503)]   // the carrier refused the configured token
    [InlineData("integration", "Forbidden", "SHIPPING_CARRIER_NOT_CONFIGURED", 503)]
    [InlineData("integration", "HTTP_ERROR", "SHIPPING_CARRIER_UNAVAILABLE", 503)]        // network failure
    [InlineData("integration", "InternalServerError", "SHIPPING_CARRIER_UNAVAILABLE", 503)]
    [InlineData("integration", "BadGateway", "SHIPPING_CARRIER_UNAVAILABLE", 503)]
    [InlineData("integration", "ServiceUnavailable", "SHIPPING_CARRIER_UNAVAILABLE", 503)]
    [InlineData("integration", "TooManyRequests", "SHIPPING_CARRIER_UNAVAILABLE", 503)]
    [InlineData("integration", "500", "SHIPPING_CARRIER_UNAVAILABLE", 503)]               // numeric code answered by the carrier
    [InlineData("timeout", "", "SHIPPING_CARRIER_TIMEOUT", 503)]
    [InlineData("notfound", "", "SHIPPING_CARRIER_NOT_CONFIGURED", 503)]
    [InlineData("integration", "BadRequest", "SHIPPING_QUOTE_FAILED", 400)]               // the carrier objects to the data itself
    [InlineData("integration", "WARD_NOT_FOUND", "SHIPPING_QUOTE_FAILED", 400)]
    public async Task CalculateShippingFeeAsync_MapsEachCarrierFailureToItsOwnCode(string kind, string carrierCode, string expectedCode, int expectedStatus)
    {
        using var db = CreateDbContext();
        Exception failure = kind switch
        {
            "timeout" => new CarrierTimeoutException("GHN fee calculation timed out.", "GHN"),
            "notfound" => new CarrierNotFoundException("GHN"),
            _ => new CarrierIntegrationException("carrier said no", "GHN", carrierCode)
        };
        var service = new Fulfillment.Application.Features.Shipping.Queries.CalculateShippingQuote.CalculateShippingQuoteQueryHandler(db, new FakeCarrierResolver(new FailingCarrierGateway(failure)));

        var result = await service.Handle(new(QuoteRequest(Guid.NewGuid(), 500)), default);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be(expectedCode);
        result.Error.StatusCode.Should().Be(expectedStatus);
    }

    [Fact]
    public async Task CalculateShippingFeeAsync_WhenTheCarrierTimesOut_IsNotLeftToTheGenericHandler()
    {
        using var db = CreateDbContext();
        var service = new Fulfillment.Application.Features.Shipping.Queries.CalculateShippingQuote.CalculateShippingQuoteQueryHandler(db, new FakeCarrierResolver(new FailingCarrierGateway(new CarrierTimeoutException("slow", "GHN"))));

        var result = await service.Handle(new(QuoteRequest(Guid.NewGuid(), 500)), default);

        // It used to escape as a CarrierTimeoutException (504 from the middleware) because only CarrierIntegrationException was caught.
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("SHIPPING_CARRIER_TIMEOUT");
    }

    [Theory]
    [InlineData(500, 30000)]
    [InlineData(750, 35000)]
    [InlineData(1500, 40000)]
    public async Task CalculateShippingFeeAsync_WithoutCarrierToken_GivesMarkedEstimateOnlyWhenEnabled(int weight, int expectedFee)
    {
        using var db = CreateDbContext();
        var service = new Fulfillment.Application.Features.Shipping.Queries.CalculateShippingQuote.CalculateShippingQuoteQueryHandler(
            db, new FakeCarrierResolver(new TokenlessCarrierGateway()), estimateOptions: new ShippingEstimateOptions(Enabled: true));

        var result = await service.Handle(new(QuoteRequest(Guid.NewGuid(), weight)), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Fee.Should().Be(expectedFee);
        result.Value.IsEstimatedFallback.Should().BeTrue();
        result.Value.ServiceName.Should().Be("ESTIMATED");
    }

    [Fact]
    public async Task CreateShipmentAsync_ShouldDynamicallyResolveWarehouseAndCarrier_AndSaveShipment()
    {
        // Arrange
        using var db = CreateDbContext();
        var sellerId = Guid.NewGuid();
        var warehouse = new Warehouse
        {
            Id = Guid.NewGuid(),
            SellerId = sellerId,
            Code = "WH_SELLER_99",
            ContactPhone = "1234123123",
            ProvinceId = 202, DistrictId = 1442, WardCode = "20101",
            Name = "Shop 99 Warehouse",
            Address = "District 1, HCM",
            IsActive = true
        };
        var carrier = new Carrier
        {
            Id = Guid.NewGuid(),
            Code = "GHN",
            Name = "Giao Hang Nhanh",
            IsActive = true
        };
        db.Warehouses.Add(warehouse);
        db.Carriers.Add(carrier);
        await db.SaveChangesAsync();

        var fakeCarrier = new FakeCarrierGateway();
        var resolver = new FakeCarrierResolver(fakeCarrier);
        var service = new Fulfillment.Application.Features.Shipments.Commands.CreateShipment.CreateShipmentCommandHandler(db, resolver);

        var subOrderId = Guid.NewGuid();
        var request = new CreateShipmentRequest(
            OrderId: Guid.NewGuid(),
            SubOrderId: subOrderId,
            SellerId: sellerId,
            RecipientName: "Tran Van B",
            RecipientPhone: "0912345678",
            ShippingAddress: "456 Le Loi, Q1",
            ToDistrictId: 1442,
            ToWardCode: "20101",
            WeightInGrams: 500);

        var rejected = await service.Handle(new(request), default);
        rejected.IsFailure.Should().BeTrue();
        rejected.Error.Code.Should().Be("SELLER_WAREHOUSE_PHONE_INVALID");
        rejected.Error.StatusCode.Should().Be(422);
        db.Shipments.Should().BeEmpty();

        warehouse.ContactPhone = "0912345678";
        await db.SaveChangesAsync();

        // Act
        var responseResult = await service.Handle(new(request), default);

        // Assert
        responseResult.IsSuccess.Should().BeTrue();
        responseResult.Value.TrackingNumber.Should().Be("GHN_TEST_123456");
        responseResult.Value.Status.Should().Be(ShipmentStatus.ReadyToPick.ToString());
        responseResult.Value.LabelUrl.Should().Be("https://labels.ghn.vn/GHN_TEST_123456.pdf");

        // Verify database persistence
        var savedShipment = await db.Shipments.FirstOrDefaultAsync(s => s.OrderId == subOrderId);
        savedShipment.Should().NotBeNull();
        savedShipment!.WarehouseId.Should().Be(warehouse.Id);
        savedShipment.CarrierId.Should().Be(carrier.Id);
        savedShipment.TrackingNumber.Should().Be("GHN_TEST_123456");
    }

    [Fact]
    public async Task CreateShipmentAsync_WhenCalledAgainForSameSubOrder_ReturnsExistingShipmentIdempotently()
    {
        // Arrange
        using var db = CreateDbContext();
        var sellerId = Guid.NewGuid();
        var warehouse = new Warehouse
        {
            Id = Guid.NewGuid(),
            SellerId = sellerId,
            Code = "WH_SELLER_02",
            ContactPhone = "0912345678",
            ProvinceId = 202, DistrictId = 1442, WardCode = "20101",
            Name = "Warehouse",
            IsActive = true
        };
        var carrier = new Carrier
        {
            Id = Guid.NewGuid(),
            Code = "GHN",
            Name = "GHN",
            IsActive = true
        };
        db.Warehouses.Add(warehouse);
        db.Carriers.Add(carrier);
        await db.SaveChangesAsync();

        var fakeCarrier = new FakeCarrierGateway();
        var resolver = new FakeCarrierResolver(fakeCarrier);
        var service = new Fulfillment.Application.Features.Shipments.Commands.CreateShipment.CreateShipmentCommandHandler(db, resolver);

        var subOrderId = Guid.NewGuid();
        var request = new CreateShipmentRequest(
            OrderId: Guid.NewGuid(),
            SubOrderId: subOrderId,
            SellerId: sellerId,
            RecipientName: "Tran Van B",
            RecipientPhone: "0912345678",
            ShippingAddress: "456 Le Loi, Q1",
            ToDistrictId: 1442,
            ToWardCode: "20101",
            WeightInGrams: 500);

        // First call
        var firstResponse = await service.Handle(new(request), default);

        // Second call with same subOrderId
        var secondResponse = await service.Handle(new(request), default);

        // Assert
        firstResponse.IsSuccess.Should().BeTrue();
        firstResponse.Value.AlreadyExisted.Should().BeFalse();
        secondResponse.IsSuccess.Should().BeTrue();
        secondResponse.Value.AlreadyExisted.Should().BeTrue();
        secondResponse.Value.ShipmentId.Should().Be(firstResponse.Value.ShipmentId);
        secondResponse.Value.TrackingNumber.Should().Be(firstResponse.Value.TrackingNumber);

        // Only one shipment in database
        var count = await db.Shipments.CountAsync(s => s.OrderId == subOrderId);
        count.Should().Be(1);
    }

    [Fact]
    public async Task CreateShipmentAsync_WhenCarrierAlreadyHasOrderByClientCode_SyncsWithoutCreatingDuplicate()
    {
        // Arrange
        using var db = CreateDbContext();
        var sellerId = Guid.NewGuid();
        var warehouse = new Warehouse
        {
            Id = Guid.NewGuid(),
            SellerId = sellerId,
            Code = "WH_SELLER_03",
            ProvinceId = 202, DistrictId = 1442, WardCode = "20101",
            Name = "Warehouse",
            IsActive = true
        };
        var carrier = new Carrier
        {
            Id = Guid.NewGuid(),
            Code = "GHN",
            Name = "GHN",
            IsActive = true
        };
        db.Warehouses.Add(warehouse);
        db.Carriers.Add(carrier);
        await db.SaveChangesAsync();

        var fakeCarrier = new FakeCarrierGateway
        {
            ExistingByClientCode = new CarrierCreateShipmentResult(
                TrackingCode: "GHN_EXISTING_999",
                ShippingFee: 25000m,
                ExpectedDeliveryTime: DateTimeOffset.UtcNow.AddDays(2),
                InitialStatus: ShipmentStatus.ReadyToPick,
                LabelUrl: "https://labels.ghn.vn/GHN_EXISTING_999.pdf")
        };
        var resolver = new FakeCarrierResolver(fakeCarrier);
        var service = new Fulfillment.Application.Features.Shipments.Commands.CreateShipment.CreateShipmentCommandHandler(db, resolver);

        var subOrderId = Guid.NewGuid();
        var request = new CreateShipmentRequest(
            OrderId: Guid.NewGuid(),
            SubOrderId: subOrderId,
            SellerId: sellerId,
            RecipientName: "Nguyen Van C",
            RecipientPhone: "0912345678",
            ShippingAddress: "789 Nguyen Hue, Q1",
            ToDistrictId: 1442,
            ToWardCode: "20101",
            WeightInGrams: 500);

        // Act
        var responseResult = await service.Handle(new(request), default);

        // Assert
        fakeCarrier.CreateCalls.Should().Be(0);
        responseResult.IsSuccess.Should().BeTrue();
        responseResult.Value.AlreadyExisted.Should().BeTrue();
        responseResult.Value.TrackingNumber.Should().Be("GHN_EXISTING_999");

        var saved = await db.Shipments.SingleOrDefaultAsync(s => s.OrderId == subOrderId);
        saved.Should().NotBeNull();
        saved!.TrackingNumber.Should().Be("GHN_EXISTING_999");
    }

    [Fact]
    public async Task CreateShipmentAsync_WhenSimulatorAndSellerHasNoWarehouse_SucceedsWithoutNullReference()
    {
        // Arrange
        using var db = CreateDbContext();
        var fallbackWarehouse = new Warehouse
        {
            Id = Guid.NewGuid(),
            SellerId = Guid.NewGuid(),
            Code = "WH_CENTRAL",
            ProvinceId = 201, DistrictId = 1442, WardCode = "20101",
            Name = "Central Warehouse",
            IsActive = true
        };
        var simCarrier = new Carrier
        {
            Id = Guid.NewGuid(),
            Code = "SIMULATOR",
            Name = "Nexus Simulator Express",
            IsActive = true
        };
        db.Warehouses.Add(fallbackWarehouse);
        db.Carriers.Add(simCarrier);
        await db.SaveChangesAsync();

        var service = new Fulfillment.Application.Features.Shipments.Commands.CreateShipment.CreateShipmentCommandHandler(db, new FakeCarrierResolver(new Fulfillment.Infrastructure.Carriers.Simulator.SimulatorGateway()));

        var sellerWithoutWarehouse = Guid.NewGuid();
        var subOrderId = Guid.NewGuid();
        var request = new CreateShipmentRequest(
            OrderId: Guid.NewGuid(),
            SubOrderId: subOrderId,
            SellerId: sellerWithoutWarehouse,
            RecipientName: "Buyer Test",
            RecipientPhone: "0912345678",
            ShippingAddress: "123 Le Loi, Q1",
            ToDistrictId: 1442,
            ToWardCode: "20101",
            WeightInGrams: 500,
            CarrierCode: "SIMULATOR");

        // Act
        var responseResult = await service.Handle(new(request), default);

        // Assert
        responseResult.IsSuccess.Should().BeTrue();
        responseResult.Value.TrackingNumber.Should().StartWith("SIM-");
        responseResult.Value.AlreadyExisted.Should().BeFalse();

        var saved = await db.Shipments.SingleOrDefaultAsync(s => s.OrderId == subOrderId);
        saved.Should().NotBeNull();
        saved!.WarehouseId.Should().Be(fallbackWarehouse.Id);
    }

    [Fact]
    public async Task CreateShipmentAsync_WhenNoWarehouseExists_ReturnsNotFoundFailure()
    {
        // Arrange
        using var db = CreateDbContext();
        var fakeCarrier = new FakeCarrierGateway();
        var resolver = new FakeCarrierResolver(fakeCarrier);
        var service = new Fulfillment.Application.Features.Shipments.Commands.CreateShipment.CreateShipmentCommandHandler(db, resolver);

        var request = new CreateShipmentRequest(
            OrderId: Guid.NewGuid(),
            SubOrderId: Guid.NewGuid(),
            SellerId: Guid.NewGuid(),
            RecipientName: "Tran Van B",
            RecipientPhone: "0912345678",
            ShippingAddress: "456 Le Loi, Q1",
            ToDistrictId: 1442,
            ToWardCode: "20101",
            WeightInGrams: 500);

        // Act & Assert
        var result = await service.Handle(new(request), default);
        result.IsFailure.Should().BeTrue();
        result.Error.StatusCode.Should().Be(404);
        result.Error.Code.Should().Be("CARRIER_NOT_FOUND");
    }
}


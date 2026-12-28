namespace Fulfillment.UnitTests;

using System;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Fulfillment.Application.Features.Warehouses.Commands.InitializeWarehouse;
using Fulfillment.Application.Features.Warehouses.Commands.UpdateWarehouse;
using Fulfillment.Application.Features.Warehouses.Commands.UpdateWarehouseBySellerId;
using Fulfillment.Application.Interfaces.Shipping;
using Fulfillment.Application.Contracts.Shipment;
using Fulfillment.Application.Contracts.Shipping;
using Fulfillment.Application.Contracts.Warehouse;
using Fulfillment.Domain.Entities;
using Fulfillment.Domain.Enums;
using Fulfillment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

/// <summary>
/// A warehouse address is always required as a whole province, district and ward chain confirmed by GHN.
/// With no trusted GHN source nothing is saved.
/// </summary>
public sealed class WarehouseAddressVerificationTests
{
    private static AppDbContext NewDb() => new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static InternalCreateWarehouseRequest Internal(Guid seller, int province = 202, int district = 1442, string ward = "20101") =>
        new(seller, seller, "Shop", "Owner", "0912345678", "1 Le Loi", province, district, ward);

    [Fact]
    public async Task A_confirmed_chain_is_saved_with_the_province_id_and_the_province_name_from_GHN()
    {
        using var db = NewDb();
        var locations = new AcceptingLocations();
        var handler = new InitializeWarehouseCommandHandler(db, locations);
        var seller = Guid.NewGuid();

        await handler.Handle(new(Internal(seller)), default);

        var saved = await db.Warehouses.SingleAsync();
        saved.ProvinceId.Should().Be(202);
        saved.DistrictId.Should().Be(1442);
        saved.WardCode.Should().Be("20101");
        saved.ProvinceName.Should().Be("Ho Chi Minh");
        locations.Asked.Should().ContainSingle().Which.Should().Be((202, 1442, "20101"));
    }

    [Theory]
    [InlineData(0, 0, "")]
    [InlineData(0, 1442, "20101")]
    [InlineData(202, 0, "20101")]
    [InlineData(202, 1442, "  ")]
    public async Task An_empty_or_incomplete_chain_is_refused_and_nothing_is_saved(int province, int district, string ward)
    {
        using var db = NewDb();
        var handler = new InitializeWarehouseCommandHandler(db, new AcceptingLocations());

        var result = await handler.Handle(new(Internal(Guid.NewGuid(), province, district, ward)), default);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("WAREHOUSE_ADDRESS_INCOMPLETE");
        (await db.Warehouses.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task A_chain_GHN_does_not_confirm_is_400_and_nothing_is_saved()
    {
        using var db = NewDb();
        var handler = new InitializeWarehouseCommandHandler(db, new AcceptingLocations { Reject = true });

        var result = await handler.Handle(new(Internal(Guid.NewGuid())), default);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("VAL_INVALID_LOCATION");
        result.Error.StatusCode.Should().Be(400);
        (await db.Warehouses.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task With_no_trusted_GHN_source_the_address_is_503_and_nothing_is_saved()
    {
        using var db = NewDb();
        var handler = new InitializeWarehouseCommandHandler(db, new AcceptingLocations { SourceDown = true });

        var result = await handler.Handle(new(Internal(Guid.NewGuid())), default);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("LOCATION_SOURCE_UNAVAILABLE");
        result.Error.StatusCode.Should().Be(503);
        (await db.Warehouses.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task The_seller_update_checks_a_changed_address_as_a_whole_chain_and_a_name_change_is_not_held_up()
    {
        using var db = NewDb();
        var locations = new AcceptingLocations();
        var initHandler = new InitializeWarehouseCommandHandler(db, locations);
        var updateHandler = new UpdateWarehouseCommandHandler(db, locations);
        var seller = Guid.NewGuid();
        await initHandler.Handle(new(Internal(seller)), default);
        var id = (await db.Warehouses.SingleAsync()).Id;
        locations.Asked.Clear();

        locations.SourceDown = true;
        await updateHandler.Handle(new(id, new UpdateWarehouseRequest("New name"), seller, IsAdmin: false), default);
        locations.Checks.Should().Be(1, "only the first save asked");
        (await db.Warehouses.SingleAsync()).Name.Should().Be("New name");

        var wardResult = await updateHandler.Handle(new(id, new UpdateWarehouseRequest("New name", WardCode: "20102"), seller, IsAdmin: false), default);
        wardResult.IsFailure.Should().BeTrue();
        wardResult.Error.StatusCode.Should().Be(503);
        (await db.Warehouses.SingleAsync()).WardCode.Should().Be("20101");

        locations.SourceDown = false;
        await updateHandler.Handle(new(id, new UpdateWarehouseRequest("New name", WardCode: "20102"), seller, IsAdmin: false), default);
        locations.Asked[^1].Should().Be((202, 1442, "20102"));
        (await db.Warehouses.SingleAsync()).WardCode.Should().Be("20102");
    }

    private sealed class Gateway : ICarrierGateway
    {
        public string Code => "GHN";
        public int Calls { get; private set; }
        public Task<CarrierFeeCalculationResult> CalculateFeeAsync(CarrierFeeCalculationRequest request, CancellationToken cancellationToken = default) { Calls++; return Task.FromResult(new CarrierFeeCalculationResult(25000m)); }
        public Task<CarrierCreateShipmentResult> CreateShipmentAsync(CarrierCreateShipmentRequest request, CancellationToken cancellationToken = default) { Calls++; return Task.FromResult(new CarrierCreateShipmentResult("GHN_X", 25000m, DateTimeOffset.UtcNow.AddDays(2), ShipmentStatus.ReadyToPick)); }
        public Task<CarrierStatusResult> GetStatusAsync(string trackingCode, CancellationToken cancellationToken = default) => Task.FromResult(new CarrierStatusResult(trackingCode, ShipmentStatus.ReadyToPick, "ready_to_pick"));
        public Task<CarrierCancelResult> CancelAsync(string trackingCode, CancellationToken cancellationToken = default) => Task.FromResult(new CarrierCancelResult(trackingCode, true, "ok"));
        public Task<string?> GetPrintTokenAsync(string trackingCode, CancellationToken cancellationToken = default) => Task.FromResult<string?>("t");
        public ShipmentStatus MapStatus(string rawCarrierStatus) => ShipmentStatus.ReadyToPick;
    }

    private sealed class Resolver(ICarrierGateway gateway) : ICarrierResolver
    {
        public ICarrierGateway Get(string? carrierCode = null) => gateway;
    }

    private static async Task<(AppDbContext Db, Fulfillment.Application.Features.Shipments.Commands.CreateShipment.CreateShipmentCommandHandler Service, Fulfillment.Application.Features.Shipping.Queries.CalculateShippingQuote.CalculateShippingQuoteQueryHandler QuoteHandler, Gateway Gateway, Guid Seller)> ShipperAsync(int provinceId, int districtId, string ward)
    {
        var db = NewDb();
        var seller = Guid.NewGuid();
        db.Carriers.Add(new Carrier { Id = Guid.NewGuid(), Code = "GHN", Name = "GHN", Priority = 1, IsActive = true });
        db.Warehouses.Add(new Warehouse { Id = Guid.NewGuid(), SellerId = seller, Code = "WH_T", Name = "W", ContactPhone = "0912345678", ProvinceId = provinceId, DistrictId = districtId, WardCode = ward, IsActive = true });
        await db.SaveChangesAsync();
        var gateway = new Gateway();
        var resolver = new Resolver(gateway);
        return (db, new(db, resolver), new(db, resolver), gateway, seller);
    }

    [Fact]
    public async Task A_quote_from_a_complete_warehouse_calls_the_carrier()
    {
        var (db, _, quoteService, gateway, seller) = await ShipperAsync(202, 1442, "20101");
        using var _ = db;

        var quoteResult = await quoteService.Handle(new(new ShopShippingQuoteRequest(seller, 0, 1442, "20101", 500)), default);

        quoteResult.IsSuccess.Should().BeTrue();
        quoteResult.Value.Fee.Should().BeGreaterThan(0);
        gateway.Calls.Should().Be(1);
    }

    [Fact]
    public async Task A_complete_warehouse_is_returned_as_it_is_and_the_lists_are_not_asked()
    {
        using var db = NewDb();
        var seller = Guid.NewGuid();
        db.Warehouses.Add(new Warehouse { Id = Guid.NewGuid(), SellerId = seller, Code = "WH_OK", Name = "Done", ProvinceId = 202, DistrictId = 1442, WardCode = "20101", IsActive = true });
        await db.SaveChangesAsync();
        var locations = new AcceptingLocations { SourceDown = true };

        await new InitializeWarehouseCommandHandler(db, locations).Handle(new(Internal(seller, ward: "20102")), default);

        (await db.Warehouses.SingleAsync()).WardCode.Should().Be("20101");
        locations.Checks.Should().Be(0);
    }

    [Fact]
    public async Task The_profile_sync_with_an_unchanged_chain_is_not_held_up()
    {
        using var db = NewDb();
        var seller = Guid.NewGuid();
        db.Warehouses.Add(new Warehouse { Id = Guid.NewGuid(), SellerId = seller, Code = "WH_S", Name = "Shop", ProvinceId = 202, DistrictId = 1442, WardCode = "20101", IsActive = true });
        await db.SaveChangesAsync();
        var locations = new AcceptingLocations { SourceDown = true };
        var handler = new UpdateWarehouseBySellerIdCommandHandler(db, locations);

        var same = new InternalUpdateSellerWarehouseRequest("Shop", "0911111111", "1 Le Loi", 202, 1442, "20101");
        await handler.Handle(new(seller, same), default);
        (await db.Warehouses.SingleAsync()).ContactPhone.Should().Be("0911111111");
        locations.Checks.Should().Be(0);
    }

    [Fact]
    public async Task An_empty_province_name_from_a_form_does_not_overwrite_the_confirmed_name()
    {
        using var db = NewDb();
        var seller = Guid.NewGuid();
        var locations = new AcceptingLocations();
        await new InitializeWarehouseCommandHandler(db, locations).Handle(new(Internal(seller)), default);
        var id = (await db.Warehouses.SingleAsync()).Id;

        await new UpdateWarehouseCommandHandler(db, locations)
            .Handle(new(id, new UpdateWarehouseRequest("Shop", ProvinceName: "", ProvinceId: 202, DistrictId: 1442, WardCode: "20102"), seller, IsAdmin: false), default);

        (await db.Warehouses.SingleAsync()).ProvinceName.Should().Be("Ho Chi Minh");
    }
}

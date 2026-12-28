namespace Fulfillment.UnitTests;

using System;
using System.Threading.Tasks;
using FluentAssertions;
using Fulfillment.Application;
using Fulfillment.Application.Features.Warehouses.Commands.InitializeWarehouse;
using Fulfillment.Application.Features.Warehouses.Commands.UpdateWarehouse;
using Fulfillment.Application.Features.Warehouses.Commands.UpdateWarehouseBySellerId;
using Fulfillment.Application.Interfaces;
using Fulfillment.Application.Interfaces.Shipping;
using Fulfillment.Application.Contracts.Warehouse;
using Fulfillment.Infrastructure.Persistence;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

/// <summary>
/// Demonstrates MediatR + ValidationBehavior + Result Pattern end-to-end without going through HTTP controllers.
/// </summary>
public sealed class MediatRPipelineTests
{
    private static ServiceProvider BuildProvider(AppDbContext db)
    {
        var services = new ServiceCollection();
        services.AddScoped<IFulfillmentDbContext>(_ => db);
        services.AddScoped<IShippingLocationService>(_ => new AcceptingLocations());
        services.AddApplicationServices();
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task ValidationBehavior_ShortCircuitsInvalidCommand_AndReturnsFailureResult()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        using var provider = BuildProvider(db);
        var mediator = provider.GetRequiredService<IMediator>();

        var sellerId = Guid.NewGuid();
        var invalidRequest = new InternalCreateWarehouseRequest(
            SellerId: sellerId,
            UserId: sellerId,
            ShopName: "Shop",
            ContactName: "Owner",
            ContactPhone: "0901234567",
            PickupAddress: "1 Le Loi",
            ProvinceId: 0,
            DistrictId: 0,
            WardCode: "");

        var result = await mediator.Send(new InitializeWarehouseCommand(invalidRequest));

        result.IsFailure.Should().BeTrue();
        result.Error.StatusCode.Should().Be(400);
        result.Error.Code.Should().Be("VAL_INVALID_PROVINCE");
        (await db.Warehouses.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Mediator_RunsHandlerAfterValidationPasses_AndPersistsWarehouse()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        using var provider = BuildProvider(db);
        var mediator = provider.GetRequiredService<IMediator>();

        var sellerId = Guid.NewGuid();
        var validRequest = new InternalCreateWarehouseRequest(
            SellerId: sellerId,
            UserId: sellerId,
            ShopName: "Valid Shop",
            ContactName: "Owner",
            ContactPhone: "0901234567",
            PickupAddress: "1 Le Loi",
            ProvinceId: 202,
            DistrictId: 1442,
            WardCode: "20101");

        var result = await mediator.Send(new InitializeWarehouseCommand(validRequest));

        result.IsSuccess.Should().BeTrue();
        result.Value.SellerId.Should().Be(sellerId);
        result.Value.Status.Should().Be("ACTIVE");
        (await db.Warehouses.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task ValidationBehavior_ShortCircuitsInvalidUpdateWarehouseCommand()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        using var provider = BuildProvider(db);
        var mediator = provider.GetRequiredService<IMediator>();

        var invalidRequest = new UpdateWarehouseRequest(
            Name: "",
            Address: "1 Le Loi",
            ContactPhone: null,
            ProvinceId: -1,
            DistrictId: null,
            WardCode: null);

        var result = await mediator.Send(new UpdateWarehouseCommand(Guid.NewGuid(), invalidRequest, Guid.NewGuid(), true));

        result.IsFailure.Should().BeTrue();
        result.Error.StatusCode.Should().Be(400);
    }

    [Fact]
    public async Task ValidationBehavior_ShortCircuitsInvalidUpdateWarehouseBySellerIdCommand()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        using var provider = BuildProvider(db);
        var mediator = provider.GetRequiredService<IMediator>();

        var invalidRequest = new InternalUpdateSellerWarehouseRequest(
            ShopName: "Shop",
            PickupAddress: null,
            ContactPhone: null,
            ProvinceId: 0,
            DistrictId: null,
            WardCode: null);

        var result = await mediator.Send(new UpdateWarehouseBySellerIdCommand(Guid.NewGuid(), invalidRequest));

        result.IsFailure.Should().BeTrue();
        result.Error.StatusCode.Should().Be(400);
        result.Error.Code.Should().Be("VAL_INVALID_PROVINCE");
    }
}

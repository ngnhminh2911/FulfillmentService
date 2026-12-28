namespace Fulfillment.UnitTests;

using System;
using System.Threading.Tasks;
using FluentAssertions;
using Fulfillment.Application.Features.Warehouses.Queries.SearchWarehouses;
using Fulfillment.Domain.Entities;
using Fulfillment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

public class WarehouseSearchTests
{
    private static AppDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options);
    }

    [Fact]
    public async Task SearchWarehousesAsync_WithNoFilters_ReturnsAllStatuses()
    {
        using var db = CreateDbContext();
        var seller1 = Guid.NewGuid();
        var seller2 = Guid.NewGuid();

        db.Warehouses.Add(new Warehouse
        {
            Id = Guid.NewGuid(),
            SellerId = seller1,
            Code = "WH-HCM-01",
            Name = "Shop Alpha Kho HCM",
            Address = "123 Nguyen Hue",
            ProvinceName = "Ho Chi Minh",
            ProvinceId = 202,
            DistrictId = 1442,
            WardCode = "20101",
            IsActive = true
        });

        db.Warehouses.Add(new Warehouse
        {
            Id = Guid.NewGuid(),
            SellerId = seller2,
            Code = "WH-HN-02",
            Name = "Shop Beta Kho HN",
            Address = "456 Ba Trieu",
            ProvinceName = "Ha Noi",
            ProvinceId = 201,
            DistrictId = 1480,
            WardCode = "10101",
            IsActive = false
        });

        await db.SaveChangesAsync();

        var handler = new SearchWarehousesQueryHandler(db);

        // Act: isActive is null -> returns all warehouses across all statuses
        var result = await handler.Handle(new SearchWarehousesQuery(1, 10), default);

        result.Items.Should().HaveCount(2);
        result.Pagination.TotalCount.Should().Be(2);
    }

    [Fact]
    public async Task SearchWarehousesAsync_FilterByProvince_ReturnsMatchingWarehouses()
    {
        using var db = CreateDbContext();
        var seller = Guid.NewGuid();

        db.Warehouses.Add(new Warehouse
        {
            Id = Guid.NewGuid(),
            SellerId = seller,
            Code = "WH-HCM",
            Name = "Kho Mien Nam",
            ProvinceName = "Ho Chi Minh",
            ProvinceId = 202,
            IsActive = true
        });

        db.Warehouses.Add(new Warehouse
        {
            Id = Guid.NewGuid(),
            SellerId = seller,
            Code = "WH-HN",
            Name = "Kho Mien Bac",
            ProvinceName = "Ha Noi",
            ProvinceId = 201,
            IsActive = true
        });

        await db.SaveChangesAsync();

        var handler = new SearchWarehousesQueryHandler(db);

        var result = await handler.Handle(new SearchWarehousesQuery(1, 10, ProvinceName: "chi minh"), default);

        result.Items.Should().HaveCount(1);
        result.Items[0].Code.Should().Be("WH-HCM");
    }

    [Fact]
    public async Task SearchWarehousesAsync_FilterByKeyword_MatchesNameAndAddress()
    {
        using var db = CreateDbContext();
        var seller = Guid.NewGuid();

        db.Warehouses.Add(new Warehouse
        {
            Id = Guid.NewGuid(),
            SellerId = seller,
            Code = "WH-ALPHA",
            Name = "Tong Kho Gia Dung",
            Address = "Duong So 5, Binh Tan",
            IsActive = true
        });

        db.Warehouses.Add(new Warehouse
        {
            Id = Guid.NewGuid(),
            SellerId = seller,
            Code = "WH-BETA",
            Name = "Kho Dien May",
            Address = "Duong Le Loi, Quan 1",
            IsActive = true
        });

        await db.SaveChangesAsync();

        var handler = new SearchWarehousesQueryHandler(db);

        var result = await handler.Handle(new SearchWarehousesQuery(1, 10, Keyword: "binh tan"), default);

        result.Items.Should().HaveCount(1);
        result.Items[0].Code.Should().Be("WH-ALPHA");
    }
}

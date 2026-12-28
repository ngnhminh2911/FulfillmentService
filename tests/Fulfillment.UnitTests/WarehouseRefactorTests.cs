namespace Fulfillment.UnitTests;

using System;
using System.Threading.Tasks;
using FluentAssertions;
using Fulfillment.Application.Common.Extensions;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Contracts.Warehouse;
using Fulfillment.Domain.Entities;
using Fulfillment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

public sealed class WarehouseRefactorTests
{
    private static AppDbContext NewDb() => new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    [Fact]
    public async Task FindOrFailureAsync_Returns404Result_WhenMissing_AndSuccess_WhenFound()
    {
        using var db = NewDb();
        var missing = await db.FindOrFailureAsync<Warehouse>(Guid.NewGuid(), Error.NotFound("WAREHOUSE_NOT_FOUND", "Warehouse was not found."));
        missing.IsFailure.Should().BeTrue();
        missing.Error.Code.Should().Be("WAREHOUSE_NOT_FOUND");
        missing.Error.StatusCode.Should().Be(404);

        var warehouse = new Warehouse { Id = Guid.NewGuid(), Code = "WH_1", Name = "Hub 1", IsActive = true };
        db.Warehouses.Add(warehouse);
        await db.SaveChangesAsync();

        var found = await db.FindOrFailureAsync<Warehouse>(warehouse.Id, Error.NotFound("WAREHOUSE_NOT_FOUND", "Warehouse was not found."));
        found.IsSuccess.Should().BeTrue();
        found.Value.Id.Should().Be(warehouse.Id);
    }

    [Fact]
    public void CreateWarehouseRequestValidator_ValidatesStaticRulesAndRequiredLocation()
    {
        var validator = new CreateWarehouseRequestValidator();

        var badDistrict = validator.Validate(new CreateWarehouseRequest("WH1", "Hub", ProvinceId: 202, DistrictId: 0, WardCode: "20101"));
        badDistrict.IsValid.Should().BeFalse();
        badDistrict.Errors.Should().Contain(e => e.ErrorCode == "VAL_INVALID_DISTRICT");

        var missingWard = validator.Validate(new CreateWarehouseRequest("WH1", "Hub", ProvinceId: 202, DistrictId: 1442));
        missingWard.IsValid.Should().BeFalse();
        missingWard.Errors.Should().Contain(e => e.ErrorCode == "VAL_INVALID_WARD");

        var missingAll = validator.Validate(new CreateWarehouseRequest("WH1", "Hub"));
        missingAll.IsValid.Should().BeFalse();
        missingAll.Errors.Should().Contain(e => e.ErrorCode == "VAL_INVALID_PROVINCE");
        missingAll.Errors.Should().Contain(e => e.ErrorCode == "VAL_INVALID_DISTRICT");
        missingAll.Errors.Should().Contain(e => e.ErrorCode == "VAL_INVALID_WARD");

        var valid = validator.Validate(new CreateWarehouseRequest("WH1", "Hub", ProvinceId: 202, DistrictId: 1442, WardCode: "20101"));
        valid.IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateAndSetStatus_ReturnForbiddenResult_WhenCallerIsNotOwner()
    {
        using var db = NewDb();
        var owner = Guid.NewGuid();
        var stranger = Guid.NewGuid();
        var warehouse = new Warehouse { Id = Guid.NewGuid(), SellerId = owner, Code = "WH_OWN", Name = "Owned", IsActive = true };
        db.Warehouses.Add(warehouse);
        await db.SaveChangesAsync();

        var handler = new Fulfillment.Application.Features.Warehouses.Commands.UpdateWarehouse.UpdateWarehouseCommandHandler(db, new AcceptingLocations());

        var updateRes = await handler.Handle(new(warehouse.Id, new UpdateWarehouseRequest("Hack"), stranger, IsAdmin: false), default);
        updateRes.IsFailure.Should().BeTrue();
        updateRes.Error.StatusCode.Should().Be(403);
        updateRes.Error.Code.Should().Be("FORBIDDEN");
    }
}

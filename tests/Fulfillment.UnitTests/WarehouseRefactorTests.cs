namespace Fulfillment.UnitTests;

using System;
using System.Threading.Tasks;
using FluentAssertions;
using Fulfillment.Application.Common.Extensions;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Services.Warehouse;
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
    public void CreateWarehouseRequestValidator_ValidatesStaticRulesAndLocationChain()
    {
        var validator = new CreateWarehouseRequestValidator();

        var badDistrict = validator.Validate(new CreateWarehouseRequest("WH1", "Hub", DistrictId: 0));
        badDistrict.IsValid.Should().BeFalse();
        badDistrict.Errors.Should().Contain(e => e.ErrorCode == "VAL_INVALID_DISTRICT");

        var incompleteLocation = validator.Validate(new CreateWarehouseRequest("WH1", "Hub", ProvinceId: 202, DistrictId: 1442));
        incompleteLocation.IsValid.Should().BeFalse();
        incompleteLocation.Errors.Should().Contain(e => e.ErrorCode == "WAREHOUSE_ADDRESS_INCOMPLETE");

        var placeholder = validator.Validate(new CreateWarehouseRequest("WH1", "Hub"));
        placeholder.IsValid.Should().BeTrue();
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

        var service = new WarehouseService(db, new AcceptingLocations());

        var updateRes = await service.UpdateAsync(warehouse.Id, new UpdateWarehouseRequest("Hack"), stranger);
        updateRes.IsFailure.Should().BeTrue();
        updateRes.Error.StatusCode.Should().Be(403);
        updateRes.Error.Code.Should().Be("FORBIDDEN");

        var statusRes = await service.SetActiveStatusAsync(warehouse.Id, false, stranger);
        statusRes.IsFailure.Should().BeTrue();
        statusRes.Error.StatusCode.Should().Be(403);
        statusRes.Error.Code.Should().Be("FORBIDDEN");
    }
}

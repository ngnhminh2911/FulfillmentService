namespace Fulfillment.Application.Contracts.Warehouse;

using System;
using System.Linq.Expressions;
using Fulfillment.Domain.Entities;

internal sealed record WarehousePatch(
    string? Name,
    string? Address,
    string? ContactPhone,
    int? ProvinceId,
    int? DistrictId,
    string? WardCode,
    string? ProvinceName,
    int? GhnShopId);

internal static class WarehouseMapper
{
    public static readonly Expression<Func<Warehouse, WarehouseDto>> DtoProjection = w =>
        new WarehouseDto(
            w.Id,
            w.Code,
            w.Name,
            w.Address,
            w.ContactPhone,
            w.ProvinceName,
            w.DistrictId,
            w.WardCode,
            w.GhnShopId,
            !w.IsActive,
            w.SellerId,
            w.ProvinceId);

    public static WarehouseDto ToDto(Warehouse w) =>
        new WarehouseDto(
            w.Id,
            w.Code,
            w.Name,
            w.Address,
            w.ContactPhone,
            w.ProvinceName,
            w.DistrictId,
            w.WardCode,
            w.GhnShopId,
            !w.IsActive,
            w.SellerId,
            w.ProvinceId);

    public static Warehouse ToEntity(
        string code,
        Guid? sellerId,
        WarehousePatch data,
        int provinceId,
        int districtId,
        string wardCode,
        string? verifiedProvinceName)
    {
        var warehouse = new Warehouse
        {
            Code = code,
            Name = (data.Name ?? string.Empty).Trim(),
            SellerId = sellerId,
            Address = data.Address?.Trim(),
            ContactPhone = data.ContactPhone?.Trim(),
            GhnShopId = data.GhnShopId,
            IsActive = true
        };

        warehouse.ApplyLocation(
            provinceId,
            districtId,
            wardCode,
            data.ProvinceName ?? verifiedProvinceName);

        return warehouse;
    }

    public static void ApplyToEntity(
        Warehouse warehouse,
        WarehousePatch patch,
        int targetProvince,
        int targetDistrict,
        string targetWard,
        bool updateLocation,
        string? verifiedProvinceName)
    {
        if (!string.IsNullOrWhiteSpace(patch.Name))
            warehouse.Name = patch.Name.Trim();
        if (patch.Address != null)
            warehouse.Address = patch.Address.Trim();
        if (patch.ContactPhone != null)
            warehouse.ContactPhone = patch.ContactPhone.Trim();
        if (patch.GhnShopId.HasValue)
            warehouse.GhnShopId = patch.GhnShopId.Value;

        if (updateLocation)
        {
            warehouse.ApplyLocation(
                targetProvince,
                targetDistrict,
                targetWard,
                !string.IsNullOrWhiteSpace(patch.ProvinceName) ? patch.ProvinceName : verifiedProvinceName);
        }
    }
}

namespace Fulfillment.Application.Services.Warehouse;

using Fulfillment.Domain.Entities;

internal static class WarehouseMapper
{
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
}

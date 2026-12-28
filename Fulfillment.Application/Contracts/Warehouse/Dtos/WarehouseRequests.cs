namespace Fulfillment.Application.Contracts.Warehouse;

using System;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

public sealed record CreateWarehouseRequest(
    [Required(ErrorMessage = "Warehouse code is required.")]
    string Code,

    [Required(ErrorMessage = "Warehouse name is required.")]
    string Name,

    string? Address = null,
    string? ContactPhone = null,
    string? ProvinceName = null,
    int DistrictId = 0,
    string WardCode = "",
    int? GhnShopId = null,
    Guid? SellerId = null,
    string? Type = null,
    int ProvinceId = 0);

public sealed record UpdateWarehouseRequest(
    [Required(ErrorMessage = "Warehouse name is required.")]
    string Name,

    string? Address = null,
    string? ContactPhone = null,
    string? ProvinceName = null,
    int? DistrictId = null,
    string? WardCode = null,
    int? GhnShopId = null,
    int? ProvinceId = null);

public sealed record InternalCreateWarehouseRequest(
    [property: JsonPropertyName("seller_id")]
    [Required(ErrorMessage = "Seller ID is required.")]
    Guid SellerId,

    [property: JsonPropertyName("user_id")]
    Guid UserId,

    [property: JsonPropertyName("shop_name")]
    [Required(ErrorMessage = "Shop name is required.")]
    string ShopName,

    [property: JsonPropertyName("contact_name")]
    string? ContactName,

    [property: JsonPropertyName("contact_phone")]
    string? ContactPhone,

    [property: JsonPropertyName("pickup_address")]
    [Required(ErrorMessage = "Pickup address is required.")]
    string PickupAddress,

    [property: JsonPropertyName("province_id")]
    int ProvinceId,

    [property: JsonPropertyName("district_id")]
    int DistrictId,

    [property: JsonPropertyName("ward_code")]
    [Required(ErrorMessage = "Ward code is required.")]
    string WardCode,

    [property: JsonPropertyName("province_name")]
    string? ProvinceName = null)
{
    [JsonIgnore]
    public Guid EffectiveSellerId => UserId != Guid.Empty ? UserId : SellerId;
}

public sealed record InternalUpdateSellerWarehouseRequest(
    [property: JsonPropertyName("shop_name")]
    string? ShopName,

    [property: JsonPropertyName("contact_phone")]
    string? ContactPhone,

    [property: JsonPropertyName("pickup_address")]
    string? PickupAddress,

    [property: JsonPropertyName("province_id")]
    int? ProvinceId,

    [property: JsonPropertyName("district_id")]
    int? DistrictId,

    [property: JsonPropertyName("ward_code")]
    string? WardCode,

    [property: JsonPropertyName("province_name")]
    string? ProvinceName = null);

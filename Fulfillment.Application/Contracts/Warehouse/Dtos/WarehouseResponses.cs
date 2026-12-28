namespace Fulfillment.Application.Contracts.Warehouse;

using System;
using System.Text.Json.Serialization;

public sealed record InternalWarehouseResponse(
    [property: JsonPropertyName("warehouse_id")]
    Guid WarehouseId,

    [property: JsonPropertyName("seller_id")]
    Guid SellerId,

    [property: JsonPropertyName("status")]
    string Status,

    [property: JsonPropertyName("created_at")]
    DateTimeOffset CreatedAt);

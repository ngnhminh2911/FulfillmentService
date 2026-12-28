namespace Fulfillment.Application.Contracts.Inventory;

using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;
using Fulfillment.Domain.Enums;

public sealed record DeclareInventoryRequest(
    [Required(ErrorMessage = "SKU ID is required.")]
    Guid SkuId,

    [Required(ErrorMessage = "Warehouse ID is required.")]
    Guid WarehouseId,

    [Range(0, int.MaxValue, ErrorMessage = "Quantity must be greater than or equal to 0.")]
    int Quantity,

    string? Note = null);

public sealed record AdjustInventoryRequest(
    [Required(ErrorMessage = "SKU ID is required.")]
    Guid SkuId,

    [Required(ErrorMessage = "Adjustment type is required.")]
    [property: JsonConverter(typeof(InventoryAdjustmentTypeJsonConverter))]
    InventoryAdjustmentType Type,

    int Quantity,

    string? Note = null,

    Guid? WarehouseId = null);

public sealed record BatchAdjustInventoryItemRequest(
    [Required(ErrorMessage = "SKU ID is required.")]
    Guid SkuId,

    [Required(ErrorMessage = "Adjustment type is required.")]
    [property: JsonConverter(typeof(InventoryAdjustmentTypeJsonConverter))]
    InventoryAdjustmentType Type,

    int Quantity,

    string? Note = null);

public sealed record BatchAdjustInventoryRequest(
    [Required(ErrorMessage = "Items list is required.")]
    [MinLength(1, ErrorMessage = "At least one inventory adjustment item is required.")]
    IReadOnlyList<BatchAdjustInventoryItemRequest> Items,

    string? Note = null,

    Guid? WarehouseId = null);

public sealed record UpdateStockThresholdRequest(
    [Range(0, 1000000, ErrorMessage = "Min stock threshold must be between 0 and 1,000,000.")]
    int MinStockThreshold,

    bool? IsLowStockAlertEnabled = null);

public sealed record InventoryAnalyticsFilterRequest(
    Guid? WarehouseId = null,
    IReadOnlyList<Guid>? SkuIds = null,
    DateTimeOffset? FromDate = null,
    DateTimeOffset? ToDate = null,
    string? SortBy = null,
    string? SortDirection = "desc",
    int Page = 1,
    int PageSize = 20);

public sealed record RecordLedgerRequest(
    [Required(ErrorMessage = "SKU ID is required.")]
    Guid SkuId,

    [Required(ErrorMessage = "Movement type is required.")]
    string MovementType,

    int Quantity,

    Guid? ReservationId = null,
    string? ReferenceType = null,
    string? ReferenceId = null,
    string? Note = null);

public sealed record InventoryLedgerFilterRequest(
    Guid? WarehouseId = null,
    Guid? SkuId = null,
    IReadOnlyList<Guid>? SkuIds = null,
    string? MovementType = null,
    string? ReferenceType = null,
    string? ReferenceId = null,
    DateTimeOffset? FromDate = null,
    DateTimeOffset? ToDate = null,
    string? Search = null,
    int Page = 1,
    int PageSize = 20);

public sealed record ReserveInventoryItemRequest(
    [Required(ErrorMessage = "SKU ID is required.")]
    Guid SkuId,

    [Range(1, int.MaxValue, ErrorMessage = "Quantity must be greater than 0.")]
    int Quantity);

public sealed record CreateReservationRequest(
    [Required(ErrorMessage = "Reference ID is required.")]
    string ReferenceId,

    [Required(ErrorMessage = "Items list cannot be null.")]
    IReadOnlyList<ReserveInventoryItemRequest> Items,

    int HoldMinutes = 30);

public sealed record ReleaseReservationItem(
    [Required] Guid SkuId,
    [Range(1, int.MaxValue)] int Quantity);

public sealed record ReleaseReservationItemsRequest(
    Guid? SubOrderId,
    [Required] string Reason,
    [Required] IReadOnlyList<ReleaseReservationItem> Items);

public sealed record BatchReleaseReservationsRequest(
    [Required] IReadOnlyList<string> ReferenceIds,
    [Required] string Reason);

public sealed class InventoryAdjustmentTypeJsonConverter : JsonConverter<InventoryAdjustmentType>
{
    public override InventoryAdjustmentType Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number)
        {
            var intValue = reader.GetInt32();
            return intValue switch
            {
                1 => InventoryAdjustmentType.Intake,
                2 => InventoryAdjustmentType.Adjust,
                _ => throw new JsonException($"Invalid adjustment type value: {intValue}. Allowed values are 1 (Intake) or 2 (Adjust).")
            };
        }

        if (reader.TokenType == JsonTokenType.String)
        {
            var stringValue = reader.GetString();
            if (string.IsNullOrWhiteSpace(stringValue))
            {
                throw new JsonException("Adjustment type cannot be empty.");
            }

            if (stringValue.Equals("Intake", StringComparison.OrdinalIgnoreCase) || stringValue == "1")
            {
                return InventoryAdjustmentType.Intake;
            }

            if (stringValue.Equals("Adjust", StringComparison.OrdinalIgnoreCase) || stringValue == "2")
            {
                return InventoryAdjustmentType.Adjust;
            }

            throw new JsonException($"Invalid adjustment type: '{stringValue}'. Allowed values are 'Intake' (1) or 'Adjust' (2).");
        }

        throw new JsonException($"Unexpected token {reader.TokenType} parsing InventoryAdjustmentType.");
    }

    public override void Write(Utf8JsonWriter writer, InventoryAdjustmentType value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value.ToString());
    }
}

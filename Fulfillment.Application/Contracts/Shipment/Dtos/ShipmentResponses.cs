namespace Fulfillment.Application.Contracts.Shipment;

using System;

public sealed record ShipmentResponse(
    Guid Id,
    Guid OrderId,
    Guid WarehouseId,
    Guid CarrierId,
    string? TrackingNumber,
    string Status,
    string ReceiverName,
    string ReceiverPhone,
    string ReceiverAddress);

public sealed record CreateShipmentResponse(
    Guid ShipmentId,
    string TrackingNumber,
    string LabelUrl,
    string Status,
    bool AlreadyExisted = false);

public sealed record ConfirmReturnData(
    Guid OrderId,
    int RestoredStock);

public sealed record ConfirmReturnResponse(
    bool Success,
    string Code,
    string Message,
    ConfirmReturnData Data);

public sealed record SimulateShipperStatusResponse(
    string TrackingNumber,
    Guid OrderId,
    string PreviousStatus,
    string CurrentStatus,
    string? CommerceStatusNotified,
    bool IsSuccess,
    string Message);


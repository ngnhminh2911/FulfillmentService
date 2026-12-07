namespace Fulfillment.Application.Services.Shipment;

using System;
using System.Linq;
using Fulfillment.Application.Exceptions;
using Fulfillment.Domain.Exceptions;

internal static class ShipmentMapper
{
    public static void ValidateAccess(Domain.Entities.Shipment shipment, Guid currentUserId, bool isAdminOrStaff)
    {
        if (isAdminOrStaff || currentUserId == Guid.Empty)
        {
            return;
        }

        var isOwner = (shipment.Warehouse != null && shipment.Warehouse.SellerId == currentUserId) ||
                      shipment.CreatedBy == currentUserId ||
                      (shipment.BuyerId.HasValue && shipment.BuyerId.Value == currentUserId);

        if (!isOwner)
        {
            throw new BusinessRuleValidationException("FORBIDDEN", "You do not have permission to view this shipment.", 403);
        }
    }

    public static ShipmentDto ToDto(Domain.Entities.Shipment s)
    {
        var items = s.Items?.Select(i => new ShipmentItemDto(
            i.SkuId,
            i.Quantity,
            i.Name,
            i.Price,
            i.Weight,
            i.Length,
            i.Width,
            i.Height)).ToList();

        var events = s.Events?.Select(e => new ShipmentEventDto(
            e.Id,
            e.CarrierStatus,
            e.Status.ToString(),
            e.Description,
            e.OccurredAt,
            e.ReasonCode,
            e.Reason,
            e.ShipperName,
            e.ShipperPhone,
            e.PodUrl,
            e.WarehouseName)).OrderBy(e => e.OccurredAt).ToList();

        var lastFailEvent = events?.LastOrDefault(e => !string.IsNullOrEmpty(e.Reason) || !string.IsNullOrEmpty(e.ReasonCode));

        return new ShipmentDto(
            s.Id,
            s.OrderId,
            s.WarehouseId,
            s.CarrierId,
            s.TrackingNumber,
            s.Status.ToString(),
            s.ReceiverName,
            s.ReceiverPhone,
            s.ReceiverAddress,
            s.BuyerId,
            s.ToProvinceName,
            s.ToDistrictId,
            s.ToWardCode,
            s.Weight,
            s.Length,
            s.Width,
            s.Height,
            s.ShippingFee,
            s.CodAmount,
            s.InsuranceValue,
            s.PrintToken,
            s.GhnOrderCode,
            s.EstimatedDeliveryAt,
            s.DeliveredAt,
            items,
            events,
            lastFailEvent?.Reason,
            lastFailEvent?.ReasonCode,
            s.CreatedAt,
            s.UpdatedAt,
            s.SubOrderNo);
    }
}

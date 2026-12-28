namespace Fulfillment.Application.Features.Shipments.Commands.CreateShipment;

using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Interfaces;
using Fulfillment.Application.Interfaces.Shipping;
using Fulfillment.Application.Contracts.Shipment;
using Fulfillment.Application.Contracts.Shipping;
using Fulfillment.Domain.Entities;
using Fulfillment.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

public sealed record CreateShipmentCommand(CreateShipmentRequest Request)
    : IRequest<Result<CreateShipmentResponse>>;

public sealed class CreateShipmentCommandHandler(
    IFulfillmentDbContext dbContext,
    ICarrierResolver carrierResolver,
    IConcurrencyLockService? lockService = null)
    : IRequestHandler<CreateShipmentCommand, Result<CreateShipmentResponse>>
{
    public async Task<Result<CreateShipmentResponse>> Handle(CreateShipmentCommand command, CancellationToken cancellationToken)
    {
        var request = command.Request;
        using var _ = lockService != null
            ? await lockService.AcquireLockAsync($"shipment:order:{request.SubOrderId}", cancellationToken: cancellationToken)
            : null;

        var existing = await dbContext.Shipments
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.OrderId == request.SubOrderId, cancellationToken);

        if (existing != null)
        {
            return new CreateShipmentResponse(
                existing.Id,
                existing.TrackingNumber ?? existing.GhnOrderCode ?? string.Empty,
                $"https://fulfillment.nexus.internal/labels/{existing.Id}.pdf",
                existing.Status.ToString(),
                AlreadyExisted: true);
        }

        var carrier = carrierResolver.Get(request.CarrierCode);
        var carrierEntity = await dbContext.Carriers
            .FirstOrDefaultAsync(c => c.Code == carrier.Code && c.IsActive, cancellationToken)
            ?? await dbContext.Carriers.FirstOrDefaultAsync(c => c.IsActive, cancellationToken);

        if (carrierEntity is null)
            return Error.NotFound("CARRIER_NOT_FOUND", $"Carrier '{carrier.Code}' was not found.");

        var warehouse = await dbContext.Warehouses
            .FirstOrDefaultAsync(w => w.SellerId == request.SellerId && w.IsActive, cancellationToken);

        if (warehouse is null && carrier.Code != "SIMULATOR")
            return Error.NotFound("WAREHOUSE_NOT_FOUND", $"Active warehouse of seller '{request.SellerId}' was not found.");

        var effectiveWarehouseId = warehouse?.Id;
        if (!effectiveWarehouseId.HasValue || effectiveWarehouseId.Value == Guid.Empty)
        {
            var anyWarehouse = await dbContext.Warehouses.FirstOrDefaultAsync(cancellationToken);
            if (anyWarehouse is null)
                return Error.NotFound("WAREHOUSE_NOT_FOUND", $"No active warehouse was found for seller '{request.SellerId}'.");
            effectiveWarehouseId = anyWarehouse.Id;
        }

        var fromAddress = new ShippingAddress(
            FullName: warehouse?.Name ?? "Seller Warehouse",
            Phone: !string.IsNullOrWhiteSpace(warehouse?.ContactPhone) ? warehouse.ContactPhone.Trim() : "0900000000",
            AddressLine: warehouse?.Address ?? "Warehouse Storage, Ho Chi Minh, Vietnam",
            WardCode: warehouse?.WardCode,
            DistrictId: warehouse?.DistrictId);

        var toAddress = new ShippingAddress(
            FullName: request.RecipientName,
            Phone: request.RecipientPhone,
            AddressLine: request.ShippingAddress,
            WardCode: request.ToWardCode,
            DistrictId: request.ToDistrictId);

        var carrierItems = request.Items != null && request.Items.Count > 0
            ? request.Items.Select(i => new ShippingParcelItem(
                SkuId: i.SkuId.ToString(),
                Name: !string.IsNullOrWhiteSpace(i.Name) ? i.Name : "Product",
                Quantity: i.Quantity,
                WeightInGrams: i.WeightInGrams ?? 100,
                LengthCm: i.LengthCm ?? 10,
                WidthCm: i.WidthCm ?? 10,
                HeightCm: i.HeightCm ?? 10)).ToList()
            : null;

        var existingOnCarrier = await carrier.FindByClientOrderCodeAsync(
            request.SubOrderId.ToString(), warehouse?.GhnShopId, cancellationToken);

        if (existingOnCarrier is null && carrier.Code == "GHN" &&
            !Regex.IsMatch(warehouse?.ContactPhone?.Trim() ?? "", @"\A(?:0|\+?84)(?:[35789][0-9]{8}|2[0-9]{9})\z"))
        {
            return new Error("SELLER_WAREHOUSE_PHONE_INVALID",
                "Update the pickup phone number in the seller's warehouse settings before retrying.", 422);
        }

        var alreadyExistedOnCarrier = existingOnCarrier != null;
        var carrierResult = existingOnCarrier ?? await carrier.CreateShipmentAsync(
            new CarrierCreateShipmentRequest(
                InternalOrderCode: request.SubOrderId.ToString(),
                FromAddress: fromAddress,
                ToAddress: toAddress,
                TotalWeightInGrams: request.WeightInGrams > 0 ? request.WeightInGrams : 500,
                LengthCm: request.LengthCm > 0 ? request.LengthCm : 20,
                WidthCm: request.WidthCm > 0 ? request.WidthCm : 15,
                HeightCm: request.HeightCm > 0 ? request.HeightCm : 10,
                CodAmount: request.CodAmount,
                Note: request.Note,
                Items: carrierItems,
                ShopId: warehouse?.GhnShopId,
                PickShiftId: request.PickShiftId),
            cancellationToken);

        var requiredNoteEnum = GHNRequiredNote.CHOXEMHANGKHONGTHU;
        if (!string.IsNullOrWhiteSpace(request.RequiredNote) &&
            Enum.TryParse<GHNRequiredNote>(request.RequiredNote, true, out var parsedNote))
        {
            requiredNoteEnum = parsedNote;
        }

        var shipment = new Shipment
        {
            Id = Guid.NewGuid(),
            OrderId = request.SubOrderId,
            SubOrderNo = string.IsNullOrWhiteSpace(request.SubOrderNo) ? null : request.SubOrderNo.Trim(),
            BuyerId = request.BuyerId,
            WarehouseId = effectiveWarehouseId.Value,
            CarrierId = carrierEntity.Id,
            ServiceType = ShippingServiceType.Standard,
            TrackingNumber = carrierResult.TrackingCode,
            Status = ShipmentStatus.ReadyToPick,
            ShippingFee = carrierResult.ShippingFee,
            ReceiverName = request.RecipientName,
            ReceiverPhone = request.RecipientPhone,
            ReceiverAddress = request.ShippingAddress,
            ToProvinceName = request.ToProvinceName,
            ToDistrictId = request.ToDistrictId,
            ToWardCode = request.ToWardCode,
            Weight = request.WeightInGrams > 0 ? request.WeightInGrams : 500,
            Length = request.LengthCm > 0 ? request.LengthCm : 20,
            Width = request.WidthCm > 0 ? request.WidthCm : 15,
            Height = request.HeightCm > 0 ? request.HeightCm : 10,
            CodAmount = request.CodAmount,
            InsuranceValue = request.InsuranceValue,
            PaymentTypeId = 1,
            RequiredNote = requiredNoteEnum,
            Note = request.Note,
            ClientOrderCode = request.SubOrderId.ToString(),
            GhnOrderCode = carrierResult.TrackingCode,
            PrintToken = carrierResult.TrackingCode,
            EstimatedDeliveryAt = carrierResult.ExpectedDeliveryTime,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
            IsDeleted = false,
            CreatedBy = request.SellerId,
            UpdatedBy = request.SellerId
        };

        if (request.Items != null && request.Items.Count > 0)
        {
            foreach (var item in request.Items)
            {
                shipment.Items.Add(new ShipmentItem
                {
                    ShipmentId = shipment.Id,
                    SkuId = item.SkuId,
                    Quantity = item.Quantity,
                    Name = !string.IsNullOrWhiteSpace(item.Name) ? item.Name : "Product",
                    Price = item.Price,
                    Weight = item.WeightInGrams ?? 100,
                    Length = item.LengthCm ?? 10,
                    Width = item.WidthCm ?? 10,
                    Height = item.HeightCm ?? 10
                });
            }
        }

        shipment.Events.Add(new ShipmentEvent
        {
            ShipmentId = shipment.Id,
            CarrierStatus = "ready_to_pick",
            Status = ShipmentEventStatus.Created,
            Description = "Shipment created and awaiting courier pickup.",
            OccurredAt = DateTimeOffset.UtcNow,
            WarehouseName = warehouse?.Name ?? "Main Warehouse"
        });

        dbContext.Shipments.Add(shipment);
        await dbContext.SaveChangesAsync(CancellationToken.None);

        return new CreateShipmentResponse(
            shipment.Id,
            shipment.TrackingNumber ?? carrierResult.TrackingCode,
            carrierResult.LabelUrl ?? $"https://fulfillment.nexus.internal/labels/{shipment.Id}.pdf",
            shipment.Status.ToString(),
            AlreadyExisted: alreadyExistedOnCarrier);
    }
}

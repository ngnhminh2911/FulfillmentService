namespace Fulfillment.Application.Services.Shipment;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Fulfillment.Application.Common.Models;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Exceptions;
using Fulfillment.Application.Interfaces;
using Fulfillment.Application.Interfaces.Shipping;
using Fulfillment.Application.Services.Shipping;
using Fulfillment.Domain.Entities;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Fulfillment.Domain.Enums;
using Fulfillment.Domain.Exceptions;

public sealed class ShipmentService : IShipmentService
{
    private readonly IFulfillmentDbContext _dbContext;
    private readonly ICarrierResolver _carrierResolver;
    private readonly IConcurrencyLockService? _lockService;
    private readonly DeliveryNotificationOutbox? _outbox;
    private readonly INotificationClient? _notificationClient;
    private readonly ILogger<ShipmentService>? _logger;

    public ShipmentService(
        IFulfillmentDbContext dbContext,
        ICarrierResolver carrierResolver,
        IConcurrencyLockService? lockService = null,
        DeliveryNotificationOutbox? outbox = null,
        INotificationClient? notificationClient = null,
        ILogger<ShipmentService>? logger = null,
        ShippingBehaviorOptions? behavior = null)
    {
        _behavior = behavior ?? new ShippingBehaviorOptions();
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _carrierResolver = carrierResolver ?? throw new ArgumentNullException(nameof(carrierResolver));
        _lockService = lockService;
        _outbox = outbox;
        _notificationClient = notificationClient;
        _logger = logger;
    }

    private static bool IsAddressIncomplete(Domain.Entities.Warehouse warehouse) =>
        !warehouse.ProvinceId.HasValue || !warehouse.DistrictId.HasValue || string.IsNullOrWhiteSpace(warehouse.WardCode);

    public async Task<Result<CreateShipmentResponse>> CreateShipmentAsync(CreateShipmentRequest request, CancellationToken cancellationToken = default)
    {

        using var _ = _lockService != null
            ? await _lockService.AcquireLockAsync($"shipment:order:{request.SubOrderId}", cancellationToken: cancellationToken)
            : null;

        // Idempotency check: strictly verify if shipment already created for this SubOrder
        var existing = await _dbContext.Shipments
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

        // Dynamically resolve active carrier entity matching the resolver carrier code
        var carrier = _carrierResolver.Get(request.CarrierCode);
        var carrierEntity = await _dbContext.Carriers
            .FirstOrDefaultAsync(c => c.Code == carrier.Code && c.IsActive, cancellationToken)
            ?? await _dbContext.Carriers
                .FirstOrDefaultAsync(c => c.IsActive, cancellationToken);

        if (carrierEntity is null)
            return Error.NotFound("CARRIER_NOT_FOUND", $"Carrier '{carrier.Code}' was not found.");

        // The sender is the seller's own active warehouse. Falling back to any other warehouse would send the parcel pickup and the
        // shipping fee to another seller's address, so a seller without one gets WAREHOUSE_NOT_FOUND and no shipment is created.
        var warehouse = await _dbContext.Warehouses
            .FirstOrDefaultAsync(w => w.SellerId == request.SellerId && w.IsActive, cancellationToken);

        if (warehouse is null && carrier.Code != "SIMULATOR")
        {
            return Error.NotFound("WAREHOUSE_NOT_FOUND", $"Active warehouse of seller '{request.SellerId}' was not found.");
        }

        if (carrier.Code != "SIMULATOR" && warehouse is not null && IsAddressIncomplete(warehouse))
        {
            return Error.Validation("WAREHOUSE_ADDRESS_INCOMPLETE", "The warehouse address is not complete or has not been confirmed yet, so no shipment can be created.");
        }

        var effectiveWarehouseId = warehouse?.Id;
        if (!effectiveWarehouseId.HasValue || effectiveWarehouseId.Value == Guid.Empty)
        {
            var anyWarehouse = await _dbContext.Warehouses.FirstOrDefaultAsync(cancellationToken);
            if (anyWarehouse is null)
                return Error.NotFound("WAREHOUSE_NOT_FOUND", $"No active warehouse was found for seller '{request.SellerId}'.");
            effectiveWarehouseId = anyWarehouse.Id;
        }

        // Construct sender warehouse address (Fix Bug 1: take real warehouse ContactPhone and DistrictId)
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
            request.SubOrderId.ToString(),
            warehouse?.GhnShopId,
            cancellationToken);

        if (existingOnCarrier is null && carrier.Code == "GHN" &&
            !System.Text.RegularExpressions.Regex.IsMatch(warehouse?.ContactPhone?.Trim() ?? "",
                @"\A(?:0|\+?84)(?:[35789][0-9]{8}|2[0-9]{9})\z"))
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

        var shipment = new Domain.Entities.Shipment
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

        _dbContext.Shipments.Add(shipment);
        // Once the carrier has created the real shipment, persist it even if the caller disconnects/times out so webhooks can correlate it.
        await _dbContext.SaveChangesAsync(CancellationToken.None);

        return new CreateShipmentResponse(
            shipment.Id,
            shipment.TrackingNumber ?? carrierResult.TrackingCode,
            carrierResult.LabelUrl ?? $"https://fulfillment.nexus.internal/labels/{shipment.Id}.pdf",
            shipment.Status.ToString(),
            AlreadyExisted: alreadyExistedOnCarrier);
    }

    public async Task<Result<CancelShipmentResponse>> CancelShipmentAsync(
        Guid shipmentId,
        string? reason,
        Guid currentUserId,
        bool isAdmin = false,
        CancellationToken cancellationToken = default)
    {
        using var _ = _lockService != null
            ? await _lockService.AcquireLockAsync($"shipment:id:{shipmentId}", cancellationToken: cancellationToken)
            : null;

        var shipment = await _dbContext.Shipments
            .Include(s => s.Warehouse)
            .Include(s => s.Carrier)
            .Include(s => s.Events)
            .FirstOrDefaultAsync(s => s.Id == shipmentId, cancellationToken);

        if (shipment is null)
            return Error.NotFound("SHIPMENT_NOT_FOUND", $"Shipment '{shipmentId}' was not found.");

        var isOwner = isAdmin ||
                      (currentUserId != Guid.Empty &&
                       ((shipment.Warehouse != null && shipment.Warehouse.SellerId == currentUserId) || shipment.CreatedBy == currentUserId));

        if (!isOwner)
        {
            return Error.Forbidden("FORBIDDEN", "You do not have permission to cancel this shipment.");
        }

        return await CancelShipmentCoreAsync(shipment, reason, cancellationToken);
    }

    public async Task<Result<CancelShipmentResponse>> CancelShipmentByOrderIdAsync(
        Guid orderId,
        string? reason = null,
        CancellationToken cancellationToken = default)
    {
        using var _ = _lockService != null
            ? await _lockService.AcquireLockAsync($"shipment:order:{orderId}", cancellationToken: cancellationToken)
            : null;

        var shipment = await _dbContext.Shipments
            .Include(s => s.Warehouse)
            .Include(s => s.Carrier)
            .Include(s => s.Events)
            .FirstOrDefaultAsync(s => s.OrderId == orderId, cancellationToken);

        if (shipment is null)
            return Error.NotFound("SHIPMENT_NOT_FOUND", $"Shipment for Order '{orderId}' was not found.");

        return await CancelShipmentCoreAsync(shipment, reason, cancellationToken);
    }

    private async Task<Result<CancelShipmentResponse>> CancelShipmentCoreAsync(
        Domain.Entities.Shipment shipment,
        string? reason,
        CancellationToken cancellationToken)
    {
        var trackingCode = shipment.GhnOrderCode ?? shipment.TrackingNumber;

        if (shipment.Status == ShipmentStatus.Cancelled)
        {
            return new CancelShipmentResponse(
                shipment.Id,
                trackingCode,
                true,
                "Shipment has already been cancelled.");
        }

        if (shipment.Status == ShipmentStatus.Delivered || shipment.Status == ShipmentStatus.Returned)
        {
            return Error.Validation(
                "SHIPMENT_CANNOT_BE_CANCELLED",
                $"Shipment in status '{shipment.Status}' cannot be cancelled.");
        }

        if (!string.IsNullOrWhiteSpace(trackingCode))
        {
            var gateway = _carrierResolver.Get(shipment.Carrier?.Code);
            var carrierResult = await gateway.CancelAsync(trackingCode, cancellationToken);
            if (!carrierResult.Success)
            {
                return Error.Validation(
                    "CARRIER_CANCELLATION_FAILED",
                    carrierResult.Message ?? "Failed to cancel shipment with the shipping carrier.");
            }
        }

        shipment.Status = ShipmentStatus.Cancelled;
        shipment.UpdatedAt = DateTimeOffset.UtcNow;

        shipment.Events.Add(new ShipmentEvent
        {
            ShipmentId = shipment.Id,
            CarrierStatus = "cancelled",
            Status = ShipmentEventStatus.Cancelled,
            Description = string.IsNullOrWhiteSpace(reason) ? "Shipment cancelled by seller/admin." : $"Shipment cancelled: {reason.Trim()}",
            OccurredAt = DateTimeOffset.UtcNow,
            Reason = reason?.Trim(),
            WarehouseName = shipment.Warehouse?.Name
        });

        await _dbContext.SaveChangesAsync(cancellationToken);

        return new CancelShipmentResponse(
            shipment.Id,
            trackingCode,
            true,
            "Shipment cancelled successfully.");
    }

    public async Task<Result<ShipmentDto>> UpdateRecipientAddressAsync(
        Guid orderId,
        UpdateRecipientAddressRequest request,
        CancellationToken cancellationToken = default)
    {
        using var _ = _lockService != null
            ? await _lockService.AcquireLockAsync($"shipment:order:{orderId}", cancellationToken: cancellationToken)
            : null;

        var shipment = await _dbContext.Shipments
            .Include(s => s.Items)
            .Include(s => s.Events)
            .Include(s => s.Warehouse)
            .Include(s => s.Carrier)
            .FirstOrDefaultAsync(s => s.OrderId == orderId, cancellationToken);

        if (shipment is null)
            return Error.NotFound("SHIPMENT_NOT_FOUND", $"Shipment for Order '{orderId}' was not found.");

        if (shipment.Status is not (ShipmentStatus.ReadyToPick or ShipmentStatus.Packed))
        {
            return Error.Conflict(
                "SHIPMENT_ALREADY_PICKED_UP",
                "Cannot change recipient address because the shipment is already being processed or picked up by carrier.");
        }

        var trackingCode = shipment.GhnOrderCode ?? shipment.TrackingNumber;
        if (!string.IsNullOrWhiteSpace(trackingCode))
        {
            var gateway = _carrierResolver.Get(shipment.Carrier?.Code);
            await gateway.UpdateOrderAsync(
                trackingCode,
                request.RecipientName,
                request.RecipientPhone,
                request.ShippingAddress,
                request.ToWardCode,
                request.ToDistrictId,
                cancellationToken);
        }

        shipment.ReceiverName = request.RecipientName;
        shipment.ReceiverPhone = request.RecipientPhone;
        shipment.ReceiverAddress = request.ShippingAddress;
        if (!string.IsNullOrWhiteSpace(request.ToProvinceName)) shipment.ToProvinceName = request.ToProvinceName;
        if (request.ToDistrictId.HasValue) shipment.ToDistrictId = request.ToDistrictId;
        if (!string.IsNullOrWhiteSpace(request.ToWardCode)) shipment.ToWardCode = request.ToWardCode;
        shipment.UpdatedAt = DateTimeOffset.UtcNow;

        shipment.Events.Add(new ShipmentEvent
        {
            ShipmentId = shipment.Id,
            CarrierStatus = "address_updated",
            Status = (ShipmentEventStatus)shipment.Status,
            Description = $"Recipient address updated to: {request.ShippingAddress}, {request.RecipientName} ({request.RecipientPhone}).",
            OccurredAt = DateTimeOffset.UtcNow,
            WarehouseName = shipment.Warehouse?.Name
        });

        await _dbContext.SaveChangesAsync(cancellationToken);

        return ShipmentMapper.ToDto(shipment);
    }

    public async Task<Result<ShipmentDto>> SyncStatusAsync(
        Guid shipmentId,
        Guid currentUserId = default,
        bool isAdminOrStaff = false,
        CancellationToken cancellationToken = default)
    {
        var shipment = await _dbContext.Shipments
            .Include(s => s.Items)
            .Include(s => s.Events)
            .Include(s => s.Warehouse)
            .FirstOrDefaultAsync(s => s.Id == shipmentId, cancellationToken);

        if (shipment is null)
            return Error.NotFound("SHIPMENT_NOT_FOUND", $"Shipment '{shipmentId}' was not found.");

        var access = ShipmentMapper.ValidateAccess(shipment, currentUserId, isAdminOrStaff);
        if (access.IsFailure)
            return access.Error;

        return await SyncStatusCoreAsync(shipment, cancellationToken);
    }

    public async Task<Result<ShipmentDto>> SyncStatusByOrderIdAsync(
        Guid orderId,
        CancellationToken cancellationToken = default)
    {
        var shipment = await _dbContext.Shipments
            .Include(s => s.Items)
            .Include(s => s.Events)
            .Include(s => s.Warehouse)
            .FirstOrDefaultAsync(s => s.OrderId == orderId, cancellationToken);

        if (shipment is null)
            return Error.NotFound("SHIPMENT_NOT_FOUND", $"Shipment for Order '{orderId}' was not found.");

        return await SyncStatusCoreAsync(shipment, cancellationToken);
    }

    private async Task<Result<ShipmentDto>> SyncStatusCoreAsync(
        Domain.Entities.Shipment shipment,
        CancellationToken cancellationToken)
    {
        var trackingCode = shipment.GhnOrderCode ?? shipment.TrackingNumber;
        if (string.IsNullOrWhiteSpace(trackingCode))
        {
            return ShipmentMapper.ToDto(shipment);
        }

        var carrier = shipment.Carrier ?? (shipment.CarrierId != Guid.Empty
            ? await _dbContext.Carriers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == shipment.CarrierId, cancellationToken)
            : null);
        var gateway = _carrierResolver.Get(carrier?.Code);
        var statusResult = await gateway.GetStatusAsync(trackingCode, cancellationToken);

        if (ShipmentStatusTransitions.IsForward(shipment.Status, statusResult.Status))
        {
            var previousStatus = shipment.Status;
            shipment.Status = statusResult.Status;
            shipment.UpdatedAt = DateTimeOffset.UtcNow;
            if (statusResult.Status == ShipmentStatus.Delivered)
            {
                shipment.DeliveredAt = statusResult.UpdatedAt ?? DateTimeOffset.UtcNow;
            }

            shipment.Events.Add(new ShipmentEvent
            {
                ShipmentId = shipment.Id,
                CarrierStatus = statusResult.RawStatus,
                Status = (ShipmentEventStatus)statusResult.Status,
                Description = $"Status synchronized from carrier: {statusResult.Description}",
                OccurredAt = statusResult.UpdatedAt ?? DateTimeOffset.UtcNow,
                WarehouseName = shipment.Warehouse?.Name
            });

            var notify = ShipmentStatusTransitions.ShouldNotifyCommerce(statusResult.Status, _behavior.EmitReturningStatus);
            string? commerceStatusNotified = null;
            WebhookAuditLog? auditLog = null;

            if (notify)
            {
                commerceStatusNotified = ShipmentStatusTransitions.MapCommerceStatus(statusResult.Status);
                auditLog = new WebhookAuditLog
                {
                    OrderCode = shipment.TrackingNumber ?? trackingCode,
                    ClientOrderCode = shipment.OrderId.ToString(),
                    EventType = "carrier_sync_status",
                    Status = statusResult.RawStatus,
                    RawJson = JsonSerializer.Serialize(statusResult),
                    ReceivedAt = DateTimeOffset.UtcNow,
                    IsProcessed = true,
                    ProcessMessage = $"Status synchronized from carrier '{previousStatus}' to '{statusResult.Status}'.",
                    NotifyOrderId = shipment.OrderId,
                    NotifyStatus = commerceStatusNotified,
                    NotifyTrackingNumber = shipment.TrackingNumber ?? trackingCode,
                    NotifyDescription = statusResult.Description ?? $"Synchronized status: {statusResult.Status}",
                    CommerceNotifyAttempts = 0,
                    CommerceNotifyNextRetryAt = DateTimeOffset.UtcNow.Add(DeliveryNotificationOutbox.FirstRetryDelay)
                };
                _dbContext.WebhookAuditLogs.Add(auditLog);
            }

            await _dbContext.SaveChangesAsync(cancellationToken);

            if (notify && _outbox != null && auditLog != null)
            {
                try
                {
                    await _outbox.TrySendAsync(auditLog, cancellationToken);
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex, "Failed to dispatch outbox notification to CommerceService for Order {OrderId} during status sync", shipment.OrderId);
                }

                if (_notificationClient != null)
                {
                    try
                    {
                        var alertRequest = new DeliveryAlertRequest
                        {
                            OrderId = shipment.OrderId,
                            ShipmentId = shipment.Id,
                            ShopId = shipment.Warehouse?.SellerId ?? shipment.WarehouseId,
                            BuyerUserId = shipment.BuyerId ?? Guid.Empty,
                            SellerUserId = shipment.Warehouse?.SellerId ?? shipment.CreatedBy,
                            TrackingNumber = shipment.TrackingNumber ?? trackingCode,
                            Status = commerceStatusNotified!,
                            Note = statusResult.Description,
                            WarehouseName = shipment.Warehouse?.Name,
                            OccurredAt = DateTimeOffset.UtcNow
                        };
                        await _notificationClient.SendDeliveryAlertAsync(alertRequest, cancellationToken);
                    }
                    catch (Exception ex)
                    {
                        _logger?.LogWarning(ex, "Failed to dispatch delivery alert to NotificationService for Order {OrderId} during status sync", shipment.OrderId);
                    }
                }
            }
        }

        return ShipmentMapper.ToDto(shipment);
    }

    public async Task<Result<PrintShippingLabelResponse>> GetPrintLabelAsync(
        Guid shipmentId,
        string pageSize,
        Guid currentUserId,
        bool isAdmin = false,
        CancellationToken cancellationToken = default)
    {
        var shipment = await _dbContext.Shipments
            .Include(s => s.Warehouse)
            .Include(s => s.Carrier)
            .FirstOrDefaultAsync(s => s.Id == shipmentId, cancellationToken);

        if (shipment is null)
            return Error.NotFound("SHIPMENT_NOT_FOUND", $"Shipment '{shipmentId}' was not found.");

        var isOwner = isAdmin ||
                      (currentUserId != Guid.Empty &&
                       ((shipment.Warehouse != null && shipment.Warehouse.SellerId == currentUserId) || shipment.CreatedBy == currentUserId));

        if (!isOwner)
        {
            return Error.Forbidden("FORBIDDEN", "You do not have permission to print label for this shipment.");
        }

        var trackingCode = shipment.GhnOrderCode ?? shipment.TrackingNumber;
        if (string.IsNullOrWhiteSpace(trackingCode))
        {
            return Error.Validation(
                "SHIPMENT_TRACKING_NOT_FOUND",
                "Shipment does not have a valid carrier tracking number.");
        }

        var normalizedPageSize = pageSize?.Trim().ToUpperInvariant() switch
        {
            "80X80" or "80*80" => "80x80",
            "52X70" or "52*70" => "52x70",
            _ => "A5"
        };

        var gateway = _carrierResolver.Get(shipment.Carrier?.Code);
        // GHN print tokens expire after ~30 minutes, so fetch a fresh token
        var printToken = await gateway.GetPrintTokenAsync(trackingCode, cancellationToken);
        if (!string.IsNullOrWhiteSpace(printToken))
        {
            shipment.PrintToken = printToken;
            shipment.UpdatedAt = DateTimeOffset.UtcNow;
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var effectiveToken = printToken ?? shipment.PrintToken;
        var printUrl = gateway.BuildPrintLabelUrl(trackingCode, effectiveToken, normalizedPageSize);

        return new PrintShippingLabelResponse(
            shipment.Id,
            trackingCode,
            effectiveToken,
            printUrl,
            normalizedPageSize);
    }

    private readonly ShippingBehaviorOptions _behavior;

}

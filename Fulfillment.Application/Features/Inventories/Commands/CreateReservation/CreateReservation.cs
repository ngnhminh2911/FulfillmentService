namespace Fulfillment.Application.Features.Inventories.Commands.CreateReservation;

using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Interfaces;
using Fulfillment.Application.Contracts.Inventory;
using Fulfillment.Domain.Constants;
using Fulfillment.Domain.Entities;
using Fulfillment.Domain.Exceptions;
using MediatR;
using Microsoft.EntityFrameworkCore;

public sealed record CreateReservationCommand(CreateReservationRequest Request)
    : IRequest<Result<InventoryReservationResponse>>;

public sealed class CreateReservationCommandHandler(
    IFulfillmentDbContext dbContext,
    IConcurrencyLockService? lockService = null)
    : IRequestHandler<CreateReservationCommand, Result<InventoryReservationResponse>>
{
    public async Task<Result<InventoryReservationResponse>> Handle(CreateReservationCommand command, CancellationToken cancellationToken)
    {
        var request = command.Request;
        if (request.Items.Count == 0)
            return Error.Validation("BUSINESS_RULE_VIOLATION", "Reservation must contain at least one item.");

        var lockKeys = request.Items.Select(i => $"inv:sku:{i.SkuId}")
            .Append($"inv:ref:{request.ReferenceId}");
        using var _ = lockService != null
            ? await lockService.AcquireLocksAsync(lockKeys, cancellationToken: cancellationToken)
            : null;

        var existing = await dbContext.InventoryReservations
            .Include(r => r.ReservationItems)
            .FirstOrDefaultAsync(r => r.ReferenceId == request.ReferenceId, cancellationToken);

        if (existing != null)
            return await InventoryReservationHelper.MapToReservationResponseAsync(dbContext, existing, cancellationToken);

        var aggregatedRequests = InventoryMapper.AggregateReservationItems(request.Items);
        var skuIds = aggregatedRequests.Select(x => x.SkuId).ToArray();
        var itemMap = await InventoryReservationHelper.GetInventoryItemMapBySkuIdsAsync(dbContext, skuIds, cancellationToken);

        var failures = new List<ReservationItemFailure>();
        foreach (var req in aggregatedRequests)
        {
            if (!itemMap.TryGetValue(req.SkuId, out var item))
            {
                failures.Add(new ReservationItemFailure(
                    req.SkuId,
                    ReservationItemErrorCodes.SkuNotFound,
                    req.Quantity,
                    0,
                    $"Inventory item for SKU '{req.SkuId}' was not found in warehouse inventory."));
                continue;
            }

            var available = item.AvailableQuantity ?? item.TotalQuantity;
            if (available < req.Quantity)
            {
                failures.Add(new ReservationItemFailure(
                    req.SkuId,
                    ReservationItemErrorCodes.InsufficientStock,
                    req.Quantity,
                    available,
                    $"Requested quantity ({req.Quantity}) exceeds available stock ({available}) for SKU '{req.SkuId}'."));
            }
        }

        if (failures.Count > 0)
        {
            return Error.Validation(
                "INSUFFICIENT_INVENTORY",
                $"Insufficient inventory for {failures.Count} SKU(s).",
                new Dictionary<string, object?> { ["items"] = failures });
        }

        var reservation = InventoryReservation.Create(request.ReferenceId, request.HoldMinutes);
        var reservationItems = InventoryMapper.HoldStockAndCreateReservationItems(reservation.Id, aggregatedRequests, itemMap);
        reservation.ReservationItems = reservationItems;

        dbContext.InventoryReservations.Add(reservation);
        dbContext.InventoryReservationItems.AddRange(reservationItems);
        await dbContext.SaveChangesAsync(cancellationToken);

        return await InventoryReservationHelper.MapToReservationResponseAsync(dbContext, reservation, cancellationToken);
    }
}

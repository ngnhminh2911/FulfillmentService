namespace Fulfillment.Application.Features.Inventories.Commands.CommitReservation;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Interfaces;
using Fulfillment.Application.Contracts.Inventory;
using Fulfillment.Domain.Enums;
using Fulfillment.Domain.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

public sealed record CommitReservationCommand(string ReferenceId)
    : IRequest<Result<InventoryReservationResponse>>;

public sealed class CommitReservationCommandHandler(
    IFulfillmentDbContext dbContext,
    IConcurrencyLockService? lockService = null)
    : IRequestHandler<CommitReservationCommand, Result<InventoryReservationResponse>>
{
    public async Task<Result<InventoryReservationResponse>> Handle(CommitReservationCommand command, CancellationToken cancellationToken)
    {
        var referenceId = command.ReferenceId;
        using var _ = lockService != null
            ? await lockService.AcquireLockAsync($"inv:ref:{referenceId}", cancellationToken: cancellationToken)
            : null;

        var reservation = await dbContext.InventoryReservations
            .Include(r => r.ReservationItems)
            .FirstOrDefaultAsync(r => r.ReferenceId == referenceId, cancellationToken);

        if (reservation == null)
        {
            var committed = await InventoryReservationHelper.TryGetCommittedReservationAsync(dbContext, referenceId, cancellationToken);
            if (committed != null)
                return committed;

            return Error.NotFound("INVENTORY_RESERVATION_NOT_FOUND", $"InventoryReservation for reference '{referenceId}' was not found.");
        }

        var itemIds = reservation.ReservationItems.Select(ri => ri.InventoryItemId).Distinct().ToList();
        var items = await dbContext.InventoryItems
            .Where(i => itemIds.Contains(i.Id))
            .ToListAsync(cancellationToken);

        var itemMap = items.ToDictionary(i => i.Id);
        var ledgers = new List<InventoryLedger>();

        foreach (var resItem in reservation.ReservationItems)
        {
            if (itemMap.TryGetValue(resItem.InventoryItemId, out var item))
            {
                item.CommitHold(resItem.Quantity);
                ledgers.Add(InventoryLedger.Create(
                    item.Id,
                    InventoryMovementType.Commit.ToString().ToUpperInvariant(),
                    resItem.Quantity,
                    referenceType: InventoryLedgerReferenceType.Order.ToString().ToUpperInvariant(),
                    referenceId: referenceId,
                    note: $"Committed {resItem.Quantity} for order {referenceId}",
                    reservationId: reservation.Id));
            }
        }

        var earliestLedger = ledgers.MinBy(l => l.CreatedAt);
        var committedAt = earliestLedger?.CreatedAt ?? DateTimeOffset.UtcNow;

        var response = await InventoryReservationHelper.MapToReservationResponseAsync(dbContext, reservation, cancellationToken);
        var committedResponse = response with { CreatedAt = committedAt };

        dbContext.InventoryLedgers.AddRange(ledgers);
        dbContext.InventoryReservations.Remove(reservation);
        await dbContext.SaveChangesAsync(cancellationToken);

        return committedResponse;
    }
}

namespace Fulfillment.Application.Features.Inventories.Commands.ReleaseReservation;

using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Interfaces;
using Fulfillment.Application.Contracts.Inventory;
using MediatR;
using Microsoft.EntityFrameworkCore;

public sealed record ReleaseReservationCommand(string ReferenceId, string? Reason)
    : IRequest<Result<InventoryReservationResponse>>;

public sealed class ReleaseReservationCommandHandler(
    IFulfillmentDbContext dbContext,
    IConcurrencyLockService? lockService = null)
    : IRequestHandler<ReleaseReservationCommand, Result<InventoryReservationResponse>>
{
    public async Task<Result<InventoryReservationResponse>> Handle(ReleaseReservationCommand command, CancellationToken cancellationToken)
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
            {
                return Error.Conflict(
                    "RESERVATION_ALREADY_COMMITTED",
                    $"Reservation '{referenceId}' has already been committed and cannot be released.",
                    new Dictionary<string, object?>
                    {
                        ["referenceId"] = referenceId,
                        ["committedAt"] = committed.CreatedAt,
                        ["reservation"] = committed
                    });
            }

            return InventoryReservationResponse.AlreadyReleased(referenceId);
        }

        await InventoryReservationHelper.ReleaseHoldItemsAsync(dbContext, reservation.ReservationItems, cancellationToken);
        var response = await InventoryReservationHelper.MapToReservationResponseAsync(dbContext, reservation, cancellationToken);

        dbContext.InventoryReservations.Remove(reservation);
        await dbContext.SaveChangesAsync(cancellationToken);

        return response;
    }
}

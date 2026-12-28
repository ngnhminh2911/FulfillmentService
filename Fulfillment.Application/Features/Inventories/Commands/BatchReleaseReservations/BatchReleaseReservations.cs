namespace Fulfillment.Application.Features.Inventories.Commands.BatchReleaseReservations;

using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Interfaces;
using Fulfillment.Application.Contracts.Inventory;
using MediatR;
using Microsoft.EntityFrameworkCore;

public sealed record BatchReleaseReservationsCommand(BatchReleaseReservationsRequest Request)
    : IRequest<Result<BatchReleaseReservationsResponse>>;

public sealed class BatchReleaseReservationsCommandHandler(
    IFulfillmentDbContext dbContext,
    IConcurrencyLockService? lockService = null)
    : IRequestHandler<BatchReleaseReservationsCommand, Result<BatchReleaseReservationsResponse>>
{
    public async Task<Result<BatchReleaseReservationsResponse>> Handle(BatchReleaseReservationsCommand command, CancellationToken cancellationToken)
    {
        var request = command.Request;
        if (request.ReferenceIds.Count == 0)
            return new BatchReleaseReservationsResponse(0, 0);

        var lockKeys = request.ReferenceIds.Select(r => $"inv:ref:{r}");
        using var _ = lockService != null
            ? await lockService.AcquireLocksAsync(lockKeys, cancellationToken: cancellationToken)
            : null;

        var reservations = await dbContext.InventoryReservations
            .Include(r => r.ReservationItems)
            .Where(r => request.ReferenceIds.Contains(r.ReferenceId))
            .ToListAsync(cancellationToken);

        if (reservations.Count == 0)
            return new BatchReleaseReservationsResponse(0, 0);

        var allItems = reservations.SelectMany(r => r.ReservationItems).ToList();
        await InventoryReservationHelper.ReleaseHoldItemsAsync(dbContext, allItems, cancellationToken);

        dbContext.InventoryReservations.RemoveRange(reservations);
        await dbContext.SaveChangesAsync(cancellationToken);

        return new BatchReleaseReservationsResponse(reservations.Count, request.ReferenceIds.Count - reservations.Count);
    }
}

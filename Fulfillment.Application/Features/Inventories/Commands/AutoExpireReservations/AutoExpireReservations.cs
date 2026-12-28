namespace Fulfillment.Application.Features.Inventories.Commands.AutoExpireReservations;

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;

public sealed record AutoExpireReservationsCommand : IRequest<Result<int>>;

public sealed class AutoExpireReservationsCommandHandler(IFulfillmentDbContext dbContext)
    : IRequestHandler<AutoExpireReservationsCommand, Result<int>>
{
    public async Task<Result<int>> Handle(AutoExpireReservationsCommand command, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var expiredReservations = await dbContext.InventoryReservations
            .Include(r => r.ReservationItems)
            .Where(r => r.ExpiresAt <= now)
            .ToListAsync(cancellationToken);

        if (expiredReservations.Count == 0)
            return 0;

        var allItems = expiredReservations.SelectMany(r => r.ReservationItems).ToList();
        await InventoryReservationHelper.ReleaseHoldItemsAsync(dbContext, allItems, cancellationToken);

        dbContext.InventoryReservations.RemoveRange(expiredReservations);
        await dbContext.SaveChangesAsync(cancellationToken);

        return expiredReservations.Count;
    }
}

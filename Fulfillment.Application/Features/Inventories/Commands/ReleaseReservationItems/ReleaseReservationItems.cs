namespace Fulfillment.Application.Features.Inventories.Commands.ReleaseReservationItems;

using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Services.Inventory;
using MediatR;

public sealed record ReleaseReservationItemsCommand(string ReferenceId, ReleaseReservationItemsRequest Request)
    : IRequest<Result<ReleaseReservationResponse>>;

public sealed class ReleaseReservationItemsCommandHandler(IInventoryReservationService reservationService)
    : IRequestHandler<ReleaseReservationItemsCommand, Result<ReleaseReservationResponse>>
{
    public Task<Result<ReleaseReservationResponse>> Handle(ReleaseReservationItemsCommand command, CancellationToken cancellationToken)
        => reservationService.ReleasePartialReservationAsync(command.ReferenceId, command.Request, cancellationToken);
}

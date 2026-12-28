namespace Fulfillment.Application.Features.Inventories.Commands.CommitReservation;

using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Services.Inventory;
using MediatR;

public sealed record CommitReservationCommand(string ReferenceId)
    : IRequest<Result<InventoryReservationResponse>>;

public sealed class CommitReservationCommandHandler(IInventoryReservationService reservationService)
    : IRequestHandler<CommitReservationCommand, Result<InventoryReservationResponse>>
{
    public Task<Result<InventoryReservationResponse>> Handle(CommitReservationCommand command, CancellationToken cancellationToken)
        => reservationService.CommitReservationAsync(command.ReferenceId, cancellationToken);
}

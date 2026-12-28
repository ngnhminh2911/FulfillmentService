namespace Fulfillment.Application.Features.Inventories.Commands.ReleaseReservation;

using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Services.Inventory;
using MediatR;

public sealed record ReleaseReservationCommand(string ReferenceId, string? Reason)
    : IRequest<Result<InventoryReservationResponse>>;

public sealed class ReleaseReservationCommandHandler(IInventoryReservationService reservationService)
    : IRequestHandler<ReleaseReservationCommand, Result<InventoryReservationResponse>>
{
    public Task<Result<InventoryReservationResponse>> Handle(ReleaseReservationCommand command, CancellationToken cancellationToken)
        => reservationService.ReleaseReservationAsync(command.ReferenceId, command.Reason, cancellationToken);
}

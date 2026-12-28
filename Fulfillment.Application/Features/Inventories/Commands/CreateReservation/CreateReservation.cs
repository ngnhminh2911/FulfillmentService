namespace Fulfillment.Application.Features.Inventories.Commands.CreateReservation;

using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Services.Inventory;
using MediatR;

public sealed record CreateReservationCommand(CreateReservationRequest Request)
    : IRequest<Result<InventoryReservationResponse>>;

public sealed class CreateReservationCommandHandler(IInventoryReservationService reservationService)
    : IRequestHandler<CreateReservationCommand, Result<InventoryReservationResponse>>
{
    public Task<Result<InventoryReservationResponse>> Handle(CreateReservationCommand command, CancellationToken cancellationToken)
        => reservationService.CreateReservationAsync(command.Request, cancellationToken);
}

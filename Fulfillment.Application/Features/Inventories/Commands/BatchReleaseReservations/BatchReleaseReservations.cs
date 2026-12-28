namespace Fulfillment.Application.Features.Inventories.Commands.BatchReleaseReservations;

using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Services.Inventory;
using MediatR;

public sealed record BatchReleaseReservationsCommand(BatchReleaseReservationsRequest Request)
    : IRequest<Result<BatchReleaseReservationsResponse>>;

public sealed class BatchReleaseReservationsCommandHandler(IInventoryReservationService reservationService)
    : IRequestHandler<BatchReleaseReservationsCommand, Result<BatchReleaseReservationsResponse>>
{
    public Task<Result<BatchReleaseReservationsResponse>> Handle(BatchReleaseReservationsCommand command, CancellationToken cancellationToken)
        => reservationService.BatchReleaseReservationsAsync(command.Request, cancellationToken);
}

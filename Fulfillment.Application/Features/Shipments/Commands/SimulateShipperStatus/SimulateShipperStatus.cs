namespace Fulfillment.Application.Features.Shipments.Commands.SimulateShipperStatus;

using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Services.Shipment;
using MediatR;

public sealed record SimulateShipperStatusCommand(SimulateShipperStatusRequest Request, string? TrackingNumber)
    : IRequest<Result<SimulateShipperStatusResponse>>;

public sealed class SimulateShipperStatusCommandHandler(IShipmentSimulationService simulationService)
    : IRequestHandler<SimulateShipperStatusCommand, Result<SimulateShipperStatusResponse>>
{
    public Task<Result<SimulateShipperStatusResponse>> Handle(SimulateShipperStatusCommand command, CancellationToken cancellationToken)
        => simulationService.SimulateShipperStatusAsync(command.Request, command.TrackingNumber, cancellationToken);
}

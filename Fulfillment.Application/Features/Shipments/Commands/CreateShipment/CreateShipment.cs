namespace Fulfillment.Application.Features.Shipments.Commands.CreateShipment;

using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Services.Shipment;
using MediatR;

public sealed record CreateShipmentCommand(CreateShipmentRequest Request)
    : IRequest<Result<CreateShipmentResponse>>;

public sealed class CreateShipmentCommandHandler(IShipmentService shipmentService)
    : IRequestHandler<CreateShipmentCommand, Result<CreateShipmentResponse>>
{
    public Task<Result<CreateShipmentResponse>> Handle(CreateShipmentCommand command, CancellationToken cancellationToken)
        => shipmentService.CreateShipmentAsync(command.Request, cancellationToken);
}

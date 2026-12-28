namespace Fulfillment.Application.Features.Shipments.Commands.CancelShipmentByOrderId;

using System;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Services.Shipment;
using MediatR;

public sealed record CancelShipmentByOrderIdCommand(Guid OrderId, string? Reason)
    : IRequest<Result<CancelShipmentResponse>>;

public sealed class CancelShipmentByOrderIdCommandHandler(IShipmentService shipmentService)
    : IRequestHandler<CancelShipmentByOrderIdCommand, Result<CancelShipmentResponse>>
{
    public Task<Result<CancelShipmentResponse>> Handle(CancelShipmentByOrderIdCommand command, CancellationToken cancellationToken)
        => shipmentService.CancelShipmentByOrderIdAsync(command.OrderId, command.Reason, cancellationToken);
}

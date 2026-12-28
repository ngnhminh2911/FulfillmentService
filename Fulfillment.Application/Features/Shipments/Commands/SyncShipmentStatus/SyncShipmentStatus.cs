namespace Fulfillment.Application.Features.Shipments.Commands.SyncShipmentStatus;

using System;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Services.Shipment;
using MediatR;

public sealed record SyncShipmentStatusCommand(Guid Id, Guid CurrentUserId, bool IsAdminOrStaff)
    : IRequest<Result<ShipmentDto>>;

public sealed class SyncShipmentStatusCommandHandler(IShipmentService shipmentService)
    : IRequestHandler<SyncShipmentStatusCommand, Result<ShipmentDto>>
{
    public Task<Result<ShipmentDto>> Handle(SyncShipmentStatusCommand command, CancellationToken cancellationToken)
        => shipmentService.SyncStatusAsync(command.Id, command.CurrentUserId, command.IsAdminOrStaff, cancellationToken);
}

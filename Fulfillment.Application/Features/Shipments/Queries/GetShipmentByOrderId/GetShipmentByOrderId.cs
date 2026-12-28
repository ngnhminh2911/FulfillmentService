namespace Fulfillment.Application.Features.Shipments.Queries.GetShipmentByOrderId;

using System;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Services.Shipment;
using MediatR;

public sealed record GetShipmentByOrderIdQuery(Guid OrderId, Guid CurrentUserId, bool IsAdminOrStaff)
    : IRequest<Result<ShipmentDto>>;

public sealed class GetShipmentByOrderIdQueryHandler(IShipmentQueryService queryService)
    : IRequestHandler<GetShipmentByOrderIdQuery, Result<ShipmentDto>>
{
    public Task<Result<ShipmentDto>> Handle(GetShipmentByOrderIdQuery query, CancellationToken cancellationToken)
        => queryService.GetByOrderIdAsync(query.OrderId, query.CurrentUserId, query.IsAdminOrStaff, cancellationToken);
}

namespace Fulfillment.Application.Features.Shipments.Queries.GetShipmentByTrackingNumber;

using System;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Services.Shipment;
using MediatR;

public sealed record GetShipmentByTrackingNumberQuery(string TrackingNumber, Guid CurrentUserId, bool IsAdminOrStaff)
    : IRequest<Result<ShipmentDto>>;

public sealed class GetShipmentByTrackingNumberQueryHandler(IShipmentQueryService queryService)
    : IRequestHandler<GetShipmentByTrackingNumberQuery, Result<ShipmentDto>>
{
    public Task<Result<ShipmentDto>> Handle(GetShipmentByTrackingNumberQuery query, CancellationToken cancellationToken)
        => queryService.GetByTrackingNumberAsync(query.TrackingNumber, query.CurrentUserId, query.IsAdminOrStaff, cancellationToken);
}

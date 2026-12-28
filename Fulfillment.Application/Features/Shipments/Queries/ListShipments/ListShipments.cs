namespace Fulfillment.Application.Features.Shipments.Queries.ListShipments;

using System;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Models;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Services.Shipment;
using MediatR;

public sealed record ListShipmentsQuery(ShipmentFilterRequest Request, Guid CurrentUserId, bool IsAdminOrStaff)
    : IRequest<Result<PagedData<ShipmentDto>>>;

public sealed class ListShipmentsQueryHandler(IShipmentQueryService queryService)
    : IRequestHandler<ListShipmentsQuery, Result<PagedData<ShipmentDto>>>
{
    public Task<Result<PagedData<ShipmentDto>>> Handle(ListShipmentsQuery query, CancellationToken cancellationToken)
        => queryService.ListShipmentsAsync(query.Request, query.CurrentUserId, query.IsAdminOrStaff, cancellationToken);
}

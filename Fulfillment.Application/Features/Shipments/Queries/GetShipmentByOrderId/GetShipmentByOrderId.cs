namespace Fulfillment.Application.Features.Shipments.Queries.GetShipmentByOrderId;

using System;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Interfaces;
using Fulfillment.Application.Contracts.Shipment;
using MediatR;
using Microsoft.EntityFrameworkCore;

public sealed record GetShipmentByOrderIdQuery(Guid OrderId, Guid CurrentUserId, bool IsAdminOrStaff)
    : IRequest<Result<ShipmentDto>>;

public sealed class GetShipmentByOrderIdQueryHandler(IFulfillmentDbContext dbContext)
    : IRequestHandler<GetShipmentByOrderIdQuery, Result<ShipmentDto>>
{
    public async Task<Result<ShipmentDto>> Handle(GetShipmentByOrderIdQuery query, CancellationToken cancellationToken)
    {
        var shipment = await dbContext.Shipments
            .AsNoTracking()
            .Include(s => s.Items)
            .Include(s => s.Events)
            .Include(s => s.Warehouse)
            .FirstOrDefaultAsync(s => s.OrderId == query.OrderId, cancellationToken);

        if (shipment is null)
            return Error.NotFound("SHIPMENT_NOT_FOUND", $"Shipment '{query.OrderId}' was not found.");

        return ShipmentMapper.ValidateAccess(shipment, query.CurrentUserId, query.IsAdminOrStaff)
            .Map(() => ShipmentMapper.ToDto(shipment));
    }
}

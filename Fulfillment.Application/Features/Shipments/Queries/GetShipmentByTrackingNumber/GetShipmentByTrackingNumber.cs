namespace Fulfillment.Application.Features.Shipments.Queries.GetShipmentByTrackingNumber;

using System;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Interfaces;
using Fulfillment.Application.Contracts.Shipment;
using MediatR;
using Microsoft.EntityFrameworkCore;

public sealed record GetShipmentByTrackingNumberQuery(string TrackingNumber, Guid CurrentUserId, bool IsAdminOrStaff)
    : IRequest<Result<ShipmentDto>>;

public sealed class GetShipmentByTrackingNumberQueryHandler(IFulfillmentDbContext dbContext)
    : IRequestHandler<GetShipmentByTrackingNumberQuery, Result<ShipmentDto>>
{
    public async Task<Result<ShipmentDto>> Handle(GetShipmentByTrackingNumberQuery query, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(query.TrackingNumber))
            return Error.Validation("VAL_INVALID_INPUT", "Tracking number is required.");

        var trimmed = query.TrackingNumber.Trim();
        var trimmedLower = trimmed.ToLowerInvariant();
        var isGuid = Guid.TryParse(trimmed, out var lookupGuid);

        var shipment = await dbContext.Shipments
            .AsNoTracking()
            .Include(s => s.Items)
            .Include(s => s.Events)
            .Include(s => s.Warehouse)
            .FirstOrDefaultAsync(s =>
                (s.TrackingNumber != null && s.TrackingNumber.ToLower() == trimmedLower) ||
                (s.GhnOrderCode != null && s.GhnOrderCode.ToLower() == trimmedLower) ||
                (s.SubOrderNo != null && s.SubOrderNo.ToLower() == trimmedLower) ||
                (s.ClientOrderCode != null && s.ClientOrderCode.ToLower() == trimmedLower) ||
                (isGuid && (s.OrderId == lookupGuid || s.Id == lookupGuid)),
                cancellationToken);

        if (shipment is null)
            return Error.NotFound("SHIPMENT_NOT_FOUND", $"Shipment '{query.TrackingNumber}' was not found.");

        return ShipmentMapper.ValidateAccess(shipment, query.CurrentUserId, query.IsAdminOrStaff)
            .Map(() => ShipmentMapper.ToDto(shipment));
    }
}

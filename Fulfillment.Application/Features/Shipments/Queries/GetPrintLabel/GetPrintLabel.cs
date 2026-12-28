namespace Fulfillment.Application.Features.Shipments.Queries.GetPrintLabel;

using System;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Interfaces;
using Fulfillment.Application.Interfaces.Shipping;
using Fulfillment.Application.Contracts.Shipment;
using MediatR;
using Microsoft.EntityFrameworkCore;

public sealed record GetPrintLabelQuery(Guid Id, string PageSize, Guid CurrentUserId, bool IsAdmin)
    : IRequest<Result<PrintShippingLabelResponse>>;

public sealed class GetPrintLabelQueryHandler(
    IFulfillmentDbContext dbContext,
    ICarrierResolver carrierResolver)
    : IRequestHandler<GetPrintLabelQuery, Result<PrintShippingLabelResponse>>
{
    public async Task<Result<PrintShippingLabelResponse>> Handle(GetPrintLabelQuery query, CancellationToken cancellationToken)
    {
        var shipment = await dbContext.Shipments
            .Include(s => s.Warehouse)
            .Include(s => s.Carrier)
            .FirstOrDefaultAsync(s => s.Id == query.Id, cancellationToken);

        if (shipment is null)
            return Error.NotFound("SHIPMENT_NOT_FOUND", $"Shipment '{query.Id}' was not found.");

        var isOwner = query.IsAdmin ||
                      (query.CurrentUserId != Guid.Empty &&
                       ((shipment.Warehouse != null && shipment.Warehouse.SellerId == query.CurrentUserId) || shipment.CreatedBy == query.CurrentUserId));

        if (!isOwner)
            return Error.Forbidden("FORBIDDEN", "You do not have permission to print label for this shipment.");

        var trackingCode = shipment.GhnOrderCode ?? shipment.TrackingNumber;
        if (string.IsNullOrWhiteSpace(trackingCode))
            return Error.Validation("SHIPMENT_TRACKING_NOT_FOUND", "Shipment does not have a valid carrier tracking number.");

        var normalizedPageSize = query.PageSize?.Trim().ToUpperInvariant() switch
        {
            "80X80" or "80*80" => "80x80",
            "52X70" or "52*70" => "52x70",
            _ => "A5"
        };

        var gateway = carrierResolver.Get(shipment.Carrier?.Code);
        var printToken = await gateway.GetPrintTokenAsync(trackingCode, cancellationToken);
        if (!string.IsNullOrWhiteSpace(printToken))
        {
            shipment.PrintToken = printToken;
            shipment.UpdatedAt = DateTimeOffset.UtcNow;
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        var effectiveToken = printToken ?? shipment.PrintToken;
        var printUrl = gateway.BuildPrintLabelUrl(trackingCode, effectiveToken, normalizedPageSize);

        return new PrintShippingLabelResponse(shipment.Id, trackingCode, effectiveToken, printUrl, normalizedPageSize);
    }
}

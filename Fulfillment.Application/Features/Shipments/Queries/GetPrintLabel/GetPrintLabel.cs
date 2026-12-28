namespace Fulfillment.Application.Features.Shipments.Queries.GetPrintLabel;

using System;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Services.Shipment;
using MediatR;

public sealed record GetPrintLabelQuery(Guid Id, string PageSize, Guid CurrentUserId, bool IsAdmin)
    : IRequest<Result<PrintShippingLabelResponse>>;

public sealed class GetPrintLabelQueryHandler(IShipmentService shipmentService)
    : IRequestHandler<GetPrintLabelQuery, Result<PrintShippingLabelResponse>>
{
    public Task<Result<PrintShippingLabelResponse>> Handle(GetPrintLabelQuery query, CancellationToken cancellationToken)
        => shipmentService.GetPrintLabelAsync(query.Id, query.PageSize, query.CurrentUserId, query.IsAdmin, cancellationToken);
}

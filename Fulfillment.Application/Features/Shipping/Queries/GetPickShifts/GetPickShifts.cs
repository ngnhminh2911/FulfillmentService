namespace Fulfillment.Application.Features.Shipping.Queries.GetPickShifts;

using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Interfaces.Shipping;
using Fulfillment.Application.Contracts.Shipping;
using MediatR;

public sealed record GetPickShiftsQuery : IRequest<IReadOnlyList<PickShiftDto>>;

public sealed class GetPickShiftsQueryHandler(IShippingLocationService locationService)
    : IRequestHandler<GetPickShiftsQuery, IReadOnlyList<PickShiftDto>>
{
    public Task<IReadOnlyList<PickShiftDto>> Handle(GetPickShiftsQuery query, CancellationToken cancellationToken)
        => locationService.GetPickShiftsAsync(cancellationToken);
}

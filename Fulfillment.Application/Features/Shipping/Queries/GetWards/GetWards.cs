namespace Fulfillment.Application.Features.Shipping.Queries.GetWards;

using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Interfaces.Shipping;
using Fulfillment.Application.Contracts.Shipping;
using MediatR;

public sealed record GetWardsQuery(int DistrictId) : IRequest<LocationList<WardDto>>;

public sealed class GetWardsQueryHandler(IShippingLocationService locationService)
    : IRequestHandler<GetWardsQuery, LocationList<WardDto>>
{
    public Task<LocationList<WardDto>> Handle(GetWardsQuery query, CancellationToken cancellationToken)
        => locationService.GetWardsAsync(query.DistrictId, cancellationToken);
}

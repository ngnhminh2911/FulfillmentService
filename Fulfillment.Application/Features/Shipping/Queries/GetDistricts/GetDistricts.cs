namespace Fulfillment.Application.Features.Shipping.Queries.GetDistricts;

using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Interfaces.Shipping;
using Fulfillment.Application.Contracts.Shipping;
using MediatR;

public sealed record GetDistrictsQuery(int ProvinceId) : IRequest<LocationList<DistrictDto>>;

public sealed class GetDistrictsQueryHandler(IShippingLocationService locationService)
    : IRequestHandler<GetDistrictsQuery, LocationList<DistrictDto>>
{
    public Task<LocationList<DistrictDto>> Handle(GetDistrictsQuery query, CancellationToken cancellationToken)
        => locationService.GetDistrictsAsync(query.ProvinceId, cancellationToken);
}

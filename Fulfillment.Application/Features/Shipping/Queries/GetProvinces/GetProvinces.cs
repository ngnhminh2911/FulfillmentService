namespace Fulfillment.Application.Features.Shipping.Queries.GetProvinces;

using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Interfaces.Shipping;
using Fulfillment.Application.Contracts.Shipping;
using MediatR;

public sealed record GetProvincesQuery : IRequest<LocationList<ProvinceDto>>;

public sealed class GetProvincesQueryHandler(IShippingLocationService locationService)
    : IRequestHandler<GetProvincesQuery, LocationList<ProvinceDto>>
{
    public Task<LocationList<ProvinceDto>> Handle(GetProvincesQuery query, CancellationToken cancellationToken)
        => locationService.GetProvincesAsync(cancellationToken);
}

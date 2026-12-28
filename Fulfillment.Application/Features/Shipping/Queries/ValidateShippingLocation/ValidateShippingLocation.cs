namespace Fulfillment.Application.Features.Shipping.Queries.ValidateShippingLocation;

using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Interfaces.Shipping;
using Fulfillment.Application.Contracts.Shipping;
using MediatR;

public sealed record ValidateShippingLocationQuery(ValidateShippingLocationRequest Request)
    : IRequest<ShippingLocationValidationResponse>;

public sealed class ValidateShippingLocationQueryHandler(IShippingLocationService locationService)
    : IRequestHandler<ValidateShippingLocationQuery, ShippingLocationValidationResponse>
{
    public Task<ShippingLocationValidationResponse> Handle(ValidateShippingLocationQuery query, CancellationToken cancellationToken)
        => locationService.ValidateLocationAsync(query.Request, cancellationToken);
}

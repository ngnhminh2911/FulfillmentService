namespace Fulfillment.Api.Controllers.Internal;

using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Api.Extensions;
using Fulfillment.Application.Features.Shipping.Queries.CalculateShippingQuote;
using Fulfillment.Application.Features.Shipping.Queries.ValidateShippingLocation;
using Fulfillment.Application.Contracts.Shipment;
using Fulfillment.Application.Contracts.Shipping;
using MediatR;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/v1/internal/shipping")]
public sealed class InternalShippingController(IMediator mediator) : ControllerBase
{
    [HttpPost("quote")]
    public async Task<IActionResult> Quote(
        [FromBody] ShopShippingQuoteRequest request,
        [FromHeader(Name = "X-Carrier-Code")] string? headerCarrierCode,
        CancellationToken cancellationToken)
    {
        var effectiveRequest = !string.IsNullOrWhiteSpace(headerCarrierCode) && string.IsNullOrWhiteSpace(request.CarrierCode)
            ? request with { CarrierCode = headerCarrierCode }
            : request;
        var result = await mediator.Send(new CalculateShippingQuoteQuery(effectiveRequest), cancellationToken);
        return result.ToActionResult(this);
    }

    [HttpPost("locations/validate")]
    public async Task<ActionResult<ShippingLocationValidationResponse>> ValidateLocation(
        [FromBody] ValidateShippingLocationRequest request,
        CancellationToken cancellationToken)
    {
        var result = await mediator.Send(new ValidateShippingLocationQuery(request), cancellationToken);
        if (!result.IsValid)
        {
            return BadRequest(new
            {
                errorCode = "VAL_INVALID_LOCATION",
                message = result.Message ?? "Specified province, district, and ward hierarchy is invalid.",
                data = result
            });
        }

        return Ok(result);
    }
}

namespace Fulfillment.Api.Controllers.Internal;

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Api.Extensions;
using Fulfillment.Application.Interfaces.Shipping;
using Fulfillment.Application.Services.Shipment;
using Fulfillment.Application.Services.Shipping;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/v1/internal/shipping")]
public sealed class InternalShippingController : ControllerBase
{
    private readonly IShippingQuoteService _quoteService;
    private readonly IShippingLocationService _locationService;

    public InternalShippingController(
        IShippingQuoteService quoteService,
        IShippingLocationService locationService)
    {
        _quoteService = quoteService ?? throw new ArgumentNullException(nameof(quoteService));
        _locationService = locationService ?? throw new ArgumentNullException(nameof(locationService));
    }

    [HttpPost("quote")]
    public async Task<IActionResult> Quote(
        [FromBody] ShopShippingQuoteRequest request,
        [FromHeader(Name = "X-Carrier-Code")] string? headerCarrierCode,
        CancellationToken cancellationToken)
    {
        var effectiveRequest = !string.IsNullOrWhiteSpace(headerCarrierCode) && string.IsNullOrWhiteSpace(request.CarrierCode)
            ? request with { CarrierCode = headerCarrierCode }
            : request;
        var result = await _quoteService.CalculateShippingFeeAsync(effectiveRequest, cancellationToken);
        return result.ToActionResult(this);
    }

    /// <summary>
    /// Validates hierarchical consistency of province, district, and ward against GHN master data.
    /// Used by UserService when saving buyer addresses and by WarehouseService when creating seller warehouses.
    /// </summary>
    [HttpPost("locations/validate")]
    public async Task<ActionResult<ShippingLocationValidationResponse>> ValidateLocation(
        [FromBody] ValidateShippingLocationRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _locationService.ValidateLocationAsync(request, cancellationToken);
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

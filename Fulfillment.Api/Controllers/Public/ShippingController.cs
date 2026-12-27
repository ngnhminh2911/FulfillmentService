namespace Fulfillment.Api.Controllers.Public;

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Api.Extensions;
using Fulfillment.Application.Interfaces.Shipping;
using Fulfillment.Application.Services.Shipment;
using Fulfillment.Application.Services.Shipping;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/v1/shipping")]
public sealed class ShippingController : ControllerBase
{
    private readonly IShippingLocationService _locationService;

    public ShippingController(IShippingLocationService locationService)
    {
        _locationService = locationService ?? throw new ArgumentNullException(nameof(locationService));
    }

    /// <summary>
    /// Retrieves all administrative provinces for shipping address configuration (cached 24h).
    /// </summary>
    [HttpGet("locations/provinces")]
    [AllowAnonymous]
    public async Task<ActionResult<IReadOnlyList<ProvinceDto>>> GetProvinces(CancellationToken cancellationToken)
    {
        var provinces = await _locationService.GetProvincesAsync(cancellationToken);
        return this.OkLocations(provinces);
    }

    /// <summary>
    /// Retrieves administrative districts within a province (cached 24h).
    /// </summary>
    [HttpGet("locations/districts")]
    [AllowAnonymous]
    public async Task<IActionResult> GetDistricts(
        [FromQuery] int provinceId,
        CancellationToken cancellationToken)
    {
        if (provinceId <= 0)
        {
            return this.BadRequestError("VAL_INVALID_INPUT", "Province ID must be greater than zero.");
        }

        var districts = await _locationService.GetDistrictsAsync(provinceId, cancellationToken);
        return this.OkLocations(districts);
    }

    /// <summary>
    /// Retrieves administrative wards within a district (cached 24h).
    /// </summary>
    [HttpGet("locations/wards")]
    [AllowAnonymous]
    public async Task<IActionResult> GetWards(
        [FromQuery] int districtId,
        CancellationToken cancellationToken)
    {
        if (districtId <= 0)
        {
            return this.BadRequestError("VAL_INVALID_INPUT", "District ID must be greater than zero.");
        }

        var wards = await _locationService.GetWardsAsync(districtId, cancellationToken);
        return this.OkLocations(wards);
    }

    /// <summary>
    /// Retrieves carrier pickup shifts for seller scheduling.
    /// </summary>
    [HttpGet("pick-shifts")]
    [AllowAnonymous]
    public async Task<ActionResult<IReadOnlyList<PickShiftDto>>> GetPickShifts(CancellationToken cancellationToken)
    {
        var shifts = await _locationService.GetPickShiftsAsync(cancellationToken);
        return Ok(shifts);
    }
}

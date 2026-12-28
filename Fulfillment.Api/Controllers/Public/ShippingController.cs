namespace Fulfillment.Api.Controllers.Public;

using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Api.Extensions;
using Fulfillment.Application.Features.Shipping.Queries.GetDistricts;
using Fulfillment.Application.Features.Shipping.Queries.GetPickShifts;
using Fulfillment.Application.Features.Shipping.Queries.GetProvinces;
using Fulfillment.Application.Features.Shipping.Queries.GetWards;
using Fulfillment.Application.Contracts.Shipping;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/v1/shipping")]
public sealed class ShippingController(IMediator mediator) : ControllerBase
{
    [HttpGet("locations/provinces")]
    [AllowAnonymous]
    public async Task<ActionResult<IReadOnlyList<ProvinceDto>>> GetProvinces(CancellationToken cancellationToken)
        => this.OkLocations(await mediator.Send(new GetProvincesQuery(), cancellationToken));

    [HttpGet("locations/districts")]
    [AllowAnonymous]
    public async Task<IActionResult> GetDistricts([FromQuery] int provinceId, CancellationToken cancellationToken)
    {
        if (provinceId <= 0)
            return this.BadRequestError("VAL_INVALID_INPUT", "Province ID must be greater than zero.");

        return this.OkLocations(await mediator.Send(new GetDistrictsQuery(provinceId), cancellationToken));
    }

    [HttpGet("locations/wards")]
    [AllowAnonymous]
    public async Task<IActionResult> GetWards([FromQuery] int districtId, CancellationToken cancellationToken)
    {
        if (districtId <= 0)
            return this.BadRequestError("VAL_INVALID_INPUT", "District ID must be greater than zero.");

        return this.OkLocations(await mediator.Send(new GetWardsQuery(districtId), cancellationToken));
    }

    [HttpGet("pick-shifts")]
    [AllowAnonymous]
    public async Task<ActionResult<IReadOnlyList<PickShiftDto>>> GetPickShifts(CancellationToken cancellationToken)
        => Ok(await mediator.Send(new GetPickShiftsQuery(), cancellationToken));
}

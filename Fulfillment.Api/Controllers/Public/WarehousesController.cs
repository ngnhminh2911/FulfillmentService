namespace Fulfillment.Api.Controllers.Public;

using System;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Api.Extensions;
using Fulfillment.Api.Filters;
using Fulfillment.Application.Common.Models;
using Fulfillment.Application.Features.Warehouses.Commands.InitializeWarehouse;
using Fulfillment.Application.Features.Warehouses.Commands.UpdateWarehouse;
using Fulfillment.Application.Features.Warehouses.Queries.GetMyWarehouse;
using Fulfillment.Application.Features.Warehouses.Queries.GetWarehouseBySellerId;
using Fulfillment.Application.Features.Warehouses.Queries.SearchWarehouses;
using Fulfillment.Application.Contracts.Warehouse;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;

[ApiController]
[Route("api/v1/warehouses")]
public class WarehousesController : ControllerBase
{
    private readonly IMediator _mediator;
    private readonly bool _provisionOnRead;

    public WarehousesController(IMediator mediator, IConfiguration configuration)
    {
        _mediator = mediator;
        _provisionOnRead = configuration.GetValue("Warehouses:ProvisionOnRead", true);
    }

    [HttpGet]
    public async Task<ActionResult<PagedData<WarehouseDto>>> List(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? keyword = null,
        [FromQuery] string? provinceName = null,
        [FromQuery] int? provinceId = null,
        [FromQuery] int? districtId = null,
        [FromQuery] bool? isActive = null,
        [FromQuery] Guid? sellerId = null,
        CancellationToken ct = default)
        => Ok(await _mediator.Send(
            new SearchWarehousesQuery(page, pageSize, keyword, provinceName, provinceId, districtId, isActive, sellerId), ct));

    [HttpGet("seller/{sellerId:guid}")]
    public async Task<IActionResult> GetBySellerId([FromRoute] Guid sellerId, CancellationToken ct)
        => (await _mediator.Send(new GetWarehouseBySellerIdQuery(sellerId), ct)).ToActionResult(this);

    [HttpGet("me")]
    [RequireRole("seller")]
    public async Task<IActionResult> GetMyWarehouse(
        [FromQuery] string? shopName = null,
        [FromQuery] string? address = null,
        CancellationToken ct = default)
    {
        if (!this.TryGetUserId(out var userId, out var errorResult))
            return errorResult;

        var result = await _mediator.Send(new GetMyWarehouseQuery(userId, _provisionOnRead, shopName, address), ct);
        return result.ToActionResult(this);
    }

    [HttpPost("initialize")]
    [RequireRole("admin", "staff")]
    public async Task<IActionResult> Initialize(
        [FromBody] InternalCreateWarehouseRequest request,
        CancellationToken ct)
        => (await _mediator.Send(new InitializeWarehouseCommand(request), ct)).ToCreatedResult(this);

    [HttpPut("{id:guid}")]
    [RequireRole("seller", "admin")]
    public async Task<IActionResult> Update(
        [FromRoute] Guid id,
        [FromBody] UpdateWarehouseRequest request,
        CancellationToken ct)
    {
        if (!this.TryGetUserId(out var userId, out var errorResult))
            return errorResult;

        return (await _mediator.Send(new UpdateWarehouseCommand(id, request, userId, this.IsAdmin()), ct)).ToActionResult(this);
    }
}

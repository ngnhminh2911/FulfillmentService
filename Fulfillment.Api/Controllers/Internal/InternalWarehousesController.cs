namespace Fulfillment.Api.Controllers.Internal;

using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Fulfillment.Api.Extensions;
using Fulfillment.Application.Services.Warehouse;

[ApiController]
[Route("api/v1/internal/warehouses")]
public sealed class InternalWarehousesController : ControllerBase
{
    private readonly IWarehouseService _warehouseService;
    private readonly IWarehouseQueryService _warehouseQueryService;

    public InternalWarehousesController(IWarehouseService warehouseService, IWarehouseQueryService warehouseQueryService)
    {
        _warehouseService = warehouseService;
        _warehouseQueryService = warehouseQueryService;
    }

    [HttpPost]
    public async Task<IActionResult> CreateInternal(
        [FromBody] InternalCreateWarehouseRequest request,
        CancellationToken cancellationToken)
        => (await _warehouseService.CreateInternalAsync(request, cancellationToken)).ToCreatedResult(this);

    [HttpGet("seller/{sellerId:guid}")]
    public async Task<ActionResult<WarehouseDto>> GetBySellerId(
        [FromRoute] Guid sellerId,
        CancellationToken cancellationToken)
    {
        var warehouse = await _warehouseQueryService.GetBySellerIdAsync(sellerId, cancellationToken);
        if (warehouse == null)
        {
            return NotFound(new { errorCode = "WAREHOUSE_NOT_FOUND", message = $"No active warehouse found for seller '{sellerId}'." });
        }
        return Ok(warehouse);
    }

    [HttpPut("seller/{sellerId:guid}")]
    public async Task<IActionResult> UpdateBySellerId(
        [FromRoute] Guid sellerId,
        [FromBody] InternalUpdateSellerWarehouseRequest request,
        CancellationToken cancellationToken)
        => (await _warehouseService.UpdateBySellerIdAsync(sellerId, request, cancellationToken)).ToActionResult(this);

    [HttpDelete("seller/{sellerId:guid}")]
    public async Task<IActionResult> DeleteBySellerId(
        [FromRoute] Guid sellerId,
        CancellationToken cancellationToken)
    {
        await _warehouseService.DeleteBySellerIdAsync(sellerId, cancellationToken);
        return NoContent();
    }
}


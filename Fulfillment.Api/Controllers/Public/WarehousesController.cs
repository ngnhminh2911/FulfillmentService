namespace Fulfillment.Api.Controllers.Public;

using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Fulfillment.Api.Extensions;
using Fulfillment.Api.Filters;
using Fulfillment.Application.Common.Models;
using Fulfillment.Application.Services.Warehouse;

[ApiController]
[Route("api/v1/warehouses")]
public class WarehousesController : ControllerBase
{
    private readonly IWarehouseService _warehouseService;
    private readonly IWarehouseQueryService _warehouseQueryService;
    private readonly bool _provisionOnRead;

    public WarehousesController(
        IWarehouseService warehouseService,
        IWarehouseQueryService warehouseQueryService,
        Microsoft.Extensions.Configuration.IConfiguration configuration)
    {
        _warehouseService = warehouseService;
        _warehouseQueryService = warehouseQueryService;
        // B6: GET /warehouses/me creates a placeholder warehouse unless this is set to false. Set it to false once every approved seller has a
        // warehouse (restored from the profile, reactivated or completed); until then false would answer 404 to sellers that have none yet.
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
    {
        if (page < 1) page = 1;
        if (pageSize < 1 || pageSize > 100) pageSize = 20;

        var warehouses = await _warehouseQueryService.SearchWarehousesAsync(
            page, pageSize, keyword, provinceName, provinceId, districtId, isActive, sellerId, ct);
        return Ok(warehouses);
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById([FromRoute] Guid id, CancellationToken ct)
        => (await _warehouseQueryService.GetByIdAsync(id, ct)).ToActionResult(this);

    [HttpGet("seller/{sellerId:guid}")]
    public async Task<IActionResult> GetBySellerId([FromRoute] Guid sellerId, CancellationToken ct)
    {
        var warehouse = await _warehouseQueryService.GetBySellerIdAsync(sellerId, ct);
        if (warehouse == null)
        {
            return this.NotFoundError("WAREHOUSE_NOT_FOUND", $"No active warehouse found for seller '{sellerId}'.");
        }

        return Ok(warehouse);
    }

    [HttpGet("me")]
    [RequireRole("seller")]
    public async Task<IActionResult> GetMyWarehouse(
        [FromQuery] Guid? sellerId = null,
        [FromQuery] string? shopName = null,
        [FromQuery] string? address = null,
        CancellationToken ct = default)
    {
        if (!this.TryGetUserId(out var userId, out var errorResult))
        {
            return errorResult;
        }

        var warehouse = _provisionOnRead
            ? await _warehouseService.GetOrProvisionForSellerAsync(userId, sellerId, shopName, address, ct)
            : await _warehouseQueryService.GetForSellerAsync(userId, sellerId, shopName, address, ct);
        if (warehouse == null)
        {
            return this.NotFoundError("WAREHOUSE_NOT_FOUND", "No active warehouse registered for your seller account.");
        }

        return Ok(warehouse);
    }

    [HttpPost("initialize")]
    [RequireRole("admin", "staff")]
    public async Task<IActionResult> Initialize(
        [FromBody] InternalCreateWarehouseRequest request,
        CancellationToken ct)
        => (await _warehouseService.CreateInternalAsync(request, ct)).ToCreatedResult(this);

    [HttpPut("seller/{sellerId:guid}")]
    [RequireRole("admin", "staff")]
    public async Task<IActionResult> UpdateBySellerId(
        [FromRoute] Guid sellerId,
        [FromBody] InternalUpdateSellerWarehouseRequest request,
        CancellationToken ct)
        => (await _warehouseService.UpdateBySellerIdAsync(sellerId, request, ct)).ToActionResult(this);

    [HttpDelete("seller/{sellerId:guid}")]
    [RequireRole("admin", "staff")]
    public async Task<IActionResult> DeleteBySellerId(
        [FromRoute] Guid sellerId,
        CancellationToken ct)
    {
        var deleted = await _warehouseService.DeleteBySellerIdAsync(sellerId, ct);
        if (!deleted)
        {
            return NoContent();
        }

        return NoContent();
    }

    [HttpPost]
    [RequireRole("seller", "admin")]
    public async Task<IActionResult> Create(
        [FromBody] CreateWarehouseRequest request,
        CancellationToken ct)
    {
        if (!this.TryGetUserId(out var userId, out var errorResult))
        {
            return errorResult;
        }

        var targetSellerId = ResolveTargetSellerId(userId, request.SellerId);
        return (await _warehouseService.CreateAsync(request, targetSellerId, ct)).ToCreatedResult(this);
    }

    [HttpPut("{id:guid}")]
    [RequireRole("seller", "admin")]
    public async Task<IActionResult> Update(
        [FromRoute] Guid id,
        [FromBody] UpdateWarehouseRequest request,
        CancellationToken ct)
    {
        if (!this.TryGetUserId(out var userId, out var errorResult))
        {
            return errorResult;
        }

        return (await _warehouseService.UpdateAsync(id, request, userId, this.IsAdmin(), ct)).ToActionResult(this);
    }

    [HttpPatch("{id:guid}/status")]
    [RequireRole("seller", "admin")]
    public async Task<IActionResult> SetActiveStatus(
        [FromRoute] Guid id,
        [FromQuery] bool isActive,
        CancellationToken ct)
    {
        if (!this.TryGetUserId(out var userId, out var errorResult))
        {
            return errorResult;
        }

        return (await _warehouseService.SetActiveStatusAsync(id, isActive, userId, this.IsAdmin(), ct)).ToActionResult(this);
    }

    private Guid? ResolveTargetSellerId(Guid currentUserId, Guid? requestedSellerId)
    {
        if (this.IsAdmin() && requestedSellerId.HasValue && requestedSellerId.Value != Guid.Empty)
            return requestedSellerId.Value;

        return currentUserId != Guid.Empty ? currentUserId : null;
    }
}

namespace Fulfillment.Api.Controllers.Public;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Api.Extensions;
using Fulfillment.Api.Filters;
using Fulfillment.Application.Features.Inventories.Commands.AdjustInventory;
using Fulfillment.Application.Features.Inventories.Commands.DeclareInventory;
using Fulfillment.Application.Features.Inventories.Commands.UpdateStockThreshold;
using Fulfillment.Application.Features.Inventories.Queries.ExportInventoryLedgers;
using Fulfillment.Application.Features.Inventories.Queries.GetDeadStockAlerts;
using Fulfillment.Application.Features.Inventories.Queries.GetInventoryBySkuId;
using Fulfillment.Application.Features.Inventories.Queries.GetInventoryBySkus;
using Fulfillment.Application.Features.Inventories.Queries.GetInventoryLedgers;
using Fulfillment.Application.Features.Inventories.Queries.GetLowStockAlerts;
using Fulfillment.Application.Contracts.Inventory;
using MediatR;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/v1/inventories")]
public sealed class InventoriesController(IMediator mediator) : ControllerBase
{
    [HttpPost("initialize")]
    [RequireRole("seller", "admin", "staff")]
    public async Task<IActionResult> InitializeInventory(
        [FromBody] DeclareInventoryRequest request,
        CancellationToken cancellationToken)
    {
        if (!this.TryGetUserId(out var userId, out var errorResult))
            return errorResult;

        var isStrictAdmin = this.HasRole("admin") || this.HasRole("administrator");
        var isStaff = this.HasRole("staff") || this.HasRole("support_staff");
        if (isStaff && !isStrictAdmin && request.Quantity != 0)
            return this.BadRequestError("VAL_INVALID_INPUT", "Staff may initialize inventory with quantity 0 only.");

        return (await mediator.Send(new DeclareInventoryCommand(request, userId, this.IsAdmin()), cancellationToken)).ToActionResult(this);
    }

    [HttpPost("adjust")]
    [RequireRole("seller", "admin")]
    public async Task<IActionResult> AdjustInventory(
        [FromBody] AdjustInventoryRequest request,
        CancellationToken cancellationToken)
    {
        if (!this.TryGetUserId(out var userId, out var errorResult))
            return errorResult;

        return (await mediator.Send(new AdjustInventoryCommand(request, userId, this.IsAdmin()), cancellationToken)).ToActionResult(this);
    }

    [HttpGet("{skuId:guid}")]
    public async Task<IActionResult> GetBySkuId([FromRoute] Guid skuId, CancellationToken cancellationToken)
        => (await mediator.Send(new GetInventoryBySkuIdQuery(skuId), cancellationToken)).ToActionResult(this);

    [HttpPost("by-skus")]
    public async Task<IActionResult> GetByListSku([FromBody] IReadOnlyList<Guid> skuIds, CancellationToken cancellationToken)
        => (await mediator.Send(new GetInventoryBySkusQuery(skuIds), cancellationToken)).ToActionResult(this);

    [HttpGet("ledgers")]
    [RequireRole("seller", "admin", "staff")]
    public async Task<IActionResult> GetLedgers([FromQuery] InventoryLedgerFilterRequest request, CancellationToken cancellationToken)
    {
        if (!this.TryGetUserId(out var userId, out var errorResult))
            return errorResult;

        return (await mediator.Send(new GetInventoryLedgersQuery(request, userId, this.IsAdmin()), cancellationToken)).ToActionResult(this);
    }

    [HttpGet("ledgers/export")]
    [RequireRole("seller", "admin", "staff")]
    public async Task<IActionResult> ExportLedgers([FromQuery] InventoryLedgerFilterRequest request, CancellationToken cancellationToken)
    {
        if (!this.TryGetUserId(out var userId, out var errorResult))
            return errorResult;

        var result = await mediator.Send(new ExportInventoryLedgersQuery(request, userId, this.IsAdmin()), cancellationToken);
        if (result.IsFailure)
            return result.Error.ToProblemResult(HttpContext);

        var fileName = $"so_cai_kho_{DateTime.UtcNow:yyyyMMdd_HHmmss}.xlsx";
        return File(result.Value, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
    }

    [HttpPut("{skuId:guid}/threshold")]
    [RequireRole("seller", "admin")]
    public async Task<IActionResult> UpdateThreshold(
        [FromRoute] Guid skuId,
        [FromBody] UpdateStockThresholdRequest request,
        CancellationToken cancellationToken)
    {
        if (!this.TryGetUserId(out var userId, out var errorResult))
            return errorResult;

        return (await mediator.Send(new UpdateStockThresholdCommand(skuId, request, userId, this.IsAdmin()), cancellationToken)).ToActionResult(this);
    }

    [HttpGet("alerts/low-stock")]
    [RequireRole("seller", "admin", "staff")]
    public async Task<IActionResult> GetLowStockAlerts(
        [FromQuery] Guid? warehouseId,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken cancellationToken)
    {
        if (!this.TryGetUserId(out var userId, out var errorResult))
            return errorResult;

        var result = await mediator.Send(new GetLowStockAlertsQuery(warehouseId, userId, this.IsAdmin()), cancellationToken);
        if (result.IsFailure)
            return result.Error.ToProblemResult(HttpContext);

        if (page.HasValue || pageSize.HasValue)
        {
            var p = Math.Max(1, page ?? 1);
            var ps = Math.Clamp(pageSize ?? 20, 1, 100);
            Response.Headers["X-Total-Count"] = result.Value.Count.ToString();
            Response.Headers["X-Page"] = p.ToString();
            Response.Headers["X-Page-Size"] = ps.ToString();
            return Ok(result.Value.Skip((p - 1) * ps).Take(ps).ToList());
        }

        return Ok(result.Value);
    }

    [HttpGet("alerts/dead-stock")]
    [RequireRole("seller", "admin", "staff")]
    public async Task<IActionResult> GetDeadStockAlerts(
        [FromQuery] Guid? warehouseId,
        [FromQuery] int days = 30,
        [FromQuery] int? page = null,
        [FromQuery] int? pageSize = null,
        CancellationToken cancellationToken = default)
    {
        if (!this.TryGetUserId(out var userId, out var errorResult))
            return errorResult;

        var result = await mediator.Send(new GetDeadStockAlertsQuery(warehouseId, days, userId, this.IsAdmin()), cancellationToken);
        if (result.IsFailure)
            return result.Error.ToProblemResult(HttpContext);

        if (page.HasValue || pageSize.HasValue)
        {
            var p = Math.Max(1, page ?? 1);
            var ps = Math.Clamp(pageSize ?? 20, 1, 100);
            Response.Headers["X-Total-Count"] = result.Value.Count.ToString();
            Response.Headers["X-Page"] = p.ToString();
            Response.Headers["X-Page-Size"] = ps.ToString();
            return Ok(result.Value.Skip((p - 1) * ps).Take(ps).ToList());
        }

        return Ok(result.Value);
    }
}

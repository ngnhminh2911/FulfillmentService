namespace Fulfillment.Api.Controllers.Internal;

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Fulfillment.Api.Extensions;
using Fulfillment.Application.Services.Inventory;

[ApiController]
[Route("api/v1/internal/inventories")]
public sealed class InternalInventoriesController : ControllerBase
{
    private readonly IInventoryStockService _inventoryAppService;
    private readonly IInventoryQueryService _inventoryQueryService;

    public InternalInventoriesController(
        IInventoryStockService inventoryAppService,
        IInventoryQueryService inventoryQueryService)
    {
        _inventoryAppService = inventoryAppService;
        _inventoryQueryService = inventoryQueryService;
    }

    [HttpPost("initialize")]
    public async Task<IActionResult> InitializeInventory(
        [FromBody] DeclareInventoryRequest request,
        CancellationToken cancellationToken)
        => (await _inventoryAppService.DeclareInventoryAsync(request, cancellationToken)).ToActionResult(this);

    [HttpPost("declare")]
    public async Task<IActionResult> DeclareInventory(
        [FromBody] DeclareInventoryRequest request,
        CancellationToken cancellationToken)
        => (await _inventoryAppService.DeclareInventoryAsync(request, cancellationToken)).ToActionResult(this);

    [HttpPost("adjust")]
    public async Task<IActionResult> AdjustInventory(
        [FromBody] AdjustInventoryRequest request,
        CancellationToken cancellationToken)
        => (await _inventoryAppService.AdjustInventoryAsync(request, cancellationToken)).ToActionResult(this);

    [HttpGet("{skuId:guid}")]
    public async Task<IActionResult> GetBySkuId(
        [FromRoute] Guid skuId,
        CancellationToken cancellationToken)
        => (await _inventoryQueryService.GetBySkuIdAsync(skuId, cancellationToken)).ToActionResult(this);

    [HttpPost("batch-get")]
    public async Task<IActionResult> GetByListSku(
        [FromBody] IReadOnlyList<Guid> skuIds,
        CancellationToken cancellationToken)
        => (await _inventoryQueryService.GetByListSkuAsync(skuIds, cancellationToken)).ToActionResult(this);

    [HttpGet("{skuId:guid}/ledgers")]
    public async Task<IActionResult> GetLedgersBySkuId(
        [FromRoute] Guid skuId,
        CancellationToken cancellationToken)
        => (await _inventoryQueryService.GetLedgersBySkuIdAsync(skuId, currentUserId: Guid.Empty, isAdmin: true, cancellationToken)).ToActionResult(this);
}

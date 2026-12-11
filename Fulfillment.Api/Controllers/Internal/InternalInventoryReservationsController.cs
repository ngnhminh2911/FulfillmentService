namespace Fulfillment.Api.Controllers.Internal;

using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Fulfillment.Application.Services.Inventory;

[ApiController]
[Route("api/v1/internal/inventories/reservations")]
public sealed class InternalInventoryReservationsController : ControllerBase
{
    private readonly IInventoryReservationService _inventoryAppService;

    public InternalInventoryReservationsController(IInventoryReservationService inventoryAppService)
    {
        _inventoryAppService = inventoryAppService;
    }

    [HttpPost]
    public async Task<IActionResult> CreateReservation(
        [FromBody] CreateReservationRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _inventoryAppService.CreateReservationAsync(request, cancellationToken);
        return Ok(result);
    }

    [HttpPost("{referenceId}/commit")]
    public async Task<IActionResult> CommitReservation(
        [FromRoute] string referenceId,
        CancellationToken cancellationToken)
    {
        var result = await _inventoryAppService.CommitReservationAsync(referenceId, cancellationToken);
        return Ok(result);
    }

    [HttpPost("{referenceId}/release")]
    public async Task<IActionResult> ReleaseReservation(
        [FromRoute] string referenceId,
        [FromQuery] string? reason,
        CancellationToken cancellationToken)
    {
        var result = await _inventoryAppService.ReleaseReservationAsync(referenceId, reason, cancellationToken);
        return Ok(result);
    }

    [HttpPost("{referenceId}/release-items")]
    public async Task<IActionResult> ReleaseReservationItems(
        [FromRoute] string referenceId,
        [FromBody] ReleaseReservationItemsRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _inventoryAppService.ReleasePartialReservationAsync(referenceId, request, cancellationToken);
        return Ok(result);
    }

    [HttpPost("batch-release")]
    public async Task<IActionResult> BatchReleaseReservations(
        [FromBody] BatchReleaseReservationsRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _inventoryAppService.BatchReleaseReservationsAsync(request, cancellationToken);
        return Ok(result);
    }

    [HttpPost("auto-expire")]
    public async Task<IActionResult> AutoExpireReservations(CancellationToken cancellationToken)
    {
        var expiredCount = await _inventoryAppService.AutoExpireReservationsAsync(cancellationToken);
        return Ok(new { expiredCount });
    }

    /// <summary>
    /// [Auction] Internal endpoint for AuctionService to lock item for live auction.
    /// </summary>
    [HttpPost("/api/v1/internal/fulfillment/auction-reserve")]
    public async Task<IActionResult> AuctionReserve(
        [FromBody] CreateReservationRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _inventoryAppService.CreateReservationAsync(request, cancellationToken);
        return Ok(result);
    }

    /// <summary>
    /// [Auction] Internal endpoint for AuctionService to release item when auction cancelled/expired.
    /// </summary>
    [HttpPost("/api/v1/internal/fulfillment/auction-release/{referenceId}")]
    [HttpPost("/api/v1/internal/fulfillment/auction-release")]
    public async Task<IActionResult> AuctionRelease(
        [FromRoute] string? referenceId,
        [FromQuery] string? refId,
        [FromQuery] string? reason,
        CancellationToken cancellationToken)
    {
        var targetRefId = !string.IsNullOrWhiteSpace(referenceId) ? referenceId : refId ?? string.Empty;
        var result = await _inventoryAppService.ReleaseReservationAsync(targetRefId, reason ?? "AUCTION_CANCELLED", cancellationToken);
        return Ok(result);
    }
}

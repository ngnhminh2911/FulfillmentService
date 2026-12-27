namespace Fulfillment.Api.Controllers.Internal;

using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Fulfillment.Api.Extensions;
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
        => (await _inventoryAppService.CreateReservationAsync(request, cancellationToken)).ToActionResult(this);

    [HttpPost("{referenceId}/commit")]
    public async Task<IActionResult> CommitReservation(
        [FromRoute] string referenceId,
        CancellationToken cancellationToken)
        => (await _inventoryAppService.CommitReservationAsync(referenceId, cancellationToken)).ToActionResult(this);

    [HttpPost("{referenceId}/release")]
    public async Task<IActionResult> ReleaseReservation(
        [FromRoute] string referenceId,
        [FromQuery] string? reason,
        CancellationToken cancellationToken)
        => (await _inventoryAppService.ReleaseReservationAsync(referenceId, reason, cancellationToken)).ToActionResult(this);

    [HttpPost("{referenceId}/release-items")]
    public async Task<IActionResult> ReleaseReservationItems(
        [FromRoute] string referenceId,
        [FromBody] ReleaseReservationItemsRequest request,
        CancellationToken cancellationToken)
        => (await _inventoryAppService.ReleasePartialReservationAsync(referenceId, request, cancellationToken)).ToActionResult(this);

    [HttpPost("batch-release")]
    public async Task<IActionResult> BatchReleaseReservations(
        [FromBody] BatchReleaseReservationsRequest request,
        CancellationToken cancellationToken)
        => (await _inventoryAppService.BatchReleaseReservationsAsync(request, cancellationToken)).ToActionResult(this);
}

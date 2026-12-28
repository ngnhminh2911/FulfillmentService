namespace Fulfillment.Api.Controllers.Internal;

using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Api.Extensions;
using Fulfillment.Application.Features.Inventories.Commands.BatchReleaseReservations;
using Fulfillment.Application.Features.Inventories.Commands.CommitReservation;
using Fulfillment.Application.Features.Inventories.Commands.CreateReservation;
using Fulfillment.Application.Features.Inventories.Commands.ReleaseReservation;
using Fulfillment.Application.Features.Inventories.Commands.ReleaseReservationItems;
using Fulfillment.Application.Contracts.Inventory;
using MediatR;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/v1/internal/inventories/reservations")]
public sealed class InternalInventoryReservationsController(IMediator mediator) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> CreateReservation(
        [FromBody] CreateReservationRequest request,
        CancellationToken cancellationToken)
        => (await mediator.Send(new CreateReservationCommand(request), cancellationToken)).ToActionResult(this);

    [HttpPost("{referenceId}/commit")]
    public async Task<IActionResult> CommitReservation(
        [FromRoute] string referenceId,
        CancellationToken cancellationToken)
        => (await mediator.Send(new CommitReservationCommand(referenceId), cancellationToken)).ToActionResult(this);

    [HttpPost("{referenceId}/release")]
    public async Task<IActionResult> ReleaseReservation(
        [FromRoute] string referenceId,
        [FromQuery] string? reason,
        CancellationToken cancellationToken)
        => (await mediator.Send(new ReleaseReservationCommand(referenceId, reason), cancellationToken)).ToActionResult(this);

    [HttpPost("{referenceId}/release-items")]
    public async Task<IActionResult> ReleaseReservationItems(
        [FromRoute] string referenceId,
        [FromBody] ReleaseReservationItemsRequest request,
        CancellationToken cancellationToken)
        => (await mediator.Send(new ReleaseReservationItemsCommand(referenceId, request), cancellationToken)).ToActionResult(this);

    [HttpPost("batch-release")]
    public async Task<IActionResult> BatchReleaseReservations(
        [FromBody] BatchReleaseReservationsRequest request,
        CancellationToken cancellationToken)
        => (await mediator.Send(new BatchReleaseReservationsCommand(request), cancellationToken)).ToActionResult(this);
}

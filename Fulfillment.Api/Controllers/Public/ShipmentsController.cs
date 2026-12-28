namespace Fulfillment.Api.Controllers.Public;

using System;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Api.Extensions;
using Fulfillment.Api.Filters;
using Fulfillment.Application.Features.Shipments.Commands.SimulateShipperStatus;
using Fulfillment.Application.Features.Shipments.Commands.SyncShipmentStatus;
using Fulfillment.Application.Features.Shipments.Queries.GetPrintLabel;
using Fulfillment.Application.Features.Shipments.Queries.GetShipmentByOrderId;
using Fulfillment.Application.Features.Shipments.Queries.GetShipmentByTrackingNumber;
using Fulfillment.Application.Features.Shipments.Queries.ListShipments;
using Fulfillment.Application.Contracts.Shipment;
using MediatR;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/v1/shipments")]
public class ShipmentsController(IMediator mediator) : ControllerBase
{
    [HttpGet]
    [RequireRole("buyer", "seller", "admin", "staff")]
    public async Task<IActionResult> ListShipments([FromQuery] ShipmentFilterRequest request, CancellationToken ct)
    {
        var userId = this.GetUserId() ?? Guid.Empty;
        var result = await mediator.Send(new ListShipmentsQuery(request, userId, this.IsAdmin() || this.IsStaff()), ct);
        return result.ToActionResult(this);
    }

    [HttpGet("{id:guid}/print-label")]
    [RequireRole("seller", "admin", "staff")]
    public async Task<IActionResult> GetPrintLabel([FromRoute] Guid id, [FromQuery] string pageSize = "A5", CancellationToken ct = default)
    {
        var userId = this.GetUserId() ?? Guid.Empty;
        var result = await mediator.Send(new GetPrintLabelQuery(id, pageSize, userId, this.IsAdmin()), ct);
        return result.ToActionResult(this);
    }

    [HttpGet("tracking/{trackingNumber}")]
    [RequireRole("buyer", "seller", "admin", "staff")]
    public async Task<IActionResult> GetByTrackingNumber([FromRoute] string trackingNumber, CancellationToken ct)
    {
        var userId = this.GetUserId() ?? Guid.Empty;
        var result = await mediator.Send(new GetShipmentByTrackingNumberQuery(trackingNumber, userId, this.IsAdmin() || this.IsStaff()), ct);
        return result.ToActionResult(this);
    }

    [HttpGet("order/{orderId:guid}")]
    [RequireRole("buyer", "seller", "admin", "staff")]
    public async Task<IActionResult> GetByOrderId([FromRoute] Guid orderId, CancellationToken ct)
    {
        var userId = this.GetUserId() ?? Guid.Empty;
        var result = await mediator.Send(new GetShipmentByOrderIdQuery(orderId, userId, this.IsAdmin() || this.IsStaff()), ct);
        return result.ToActionResult(this);
    }

    [HttpPost("{id:guid}/sync-status")]
    [RequireRole("seller", "admin", "staff")]
    public async Task<IActionResult> SyncStatus([FromRoute] Guid id, CancellationToken ct)
    {
        var userId = this.GetUserId() ?? Guid.Empty;
        var result = await mediator.Send(new SyncShipmentStatusCommand(id, userId, this.IsAdmin() || this.IsStaff()), ct);
        return result.ToActionResult(this);
    }

    [HttpPost("{trackingNumber}/simulate-shipper-status")]
    [RequireRole("admin", "staff")]
    public async Task<IActionResult> SimulateShipperStatus(
        [FromRoute] string? trackingNumber,
        [FromBody] SimulateShipperStatusRequest request,
        CancellationToken ct)
        => (await mediator.Send(new SimulateShipperStatusCommand(request, trackingNumber), ct)).ToActionResult(this);
}

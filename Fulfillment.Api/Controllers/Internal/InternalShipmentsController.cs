namespace Fulfillment.Api.Controllers.Internal;

using System;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Api.Extensions;
using Fulfillment.Application.Features.Shipments.Commands.CancelShipmentByOrderId;
using Fulfillment.Application.Features.Shipments.Commands.CreateShipment;
using Fulfillment.Application.Contracts.Shipment;
using MediatR;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/v1/internal/shipments")]
public sealed class InternalShipmentsController(IMediator mediator) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> CreateShipment(
        [FromBody] CreateShipmentRequest request,
        [FromHeader(Name = "X-Carrier-Code")] string? headerCarrierCode,
        CancellationToken cancellationToken)
    {
        var effectiveRequest = !string.IsNullOrWhiteSpace(headerCarrierCode) && string.IsNullOrWhiteSpace(request.CarrierCode)
            ? request with { CarrierCode = headerCarrierCode }
            : request;
        var result = await mediator.Send(new CreateShipmentCommand(effectiveRequest), cancellationToken);
        return result.ToActionResult(this);
    }

    [HttpPost("order/{orderId:guid}/cancel")]
    public async Task<IActionResult> CancelByOrderId(
        [FromRoute] Guid orderId,
        [FromBody] CancelShipmentRequest? request,
        CancellationToken cancellationToken)
        => (await mediator.Send(new CancelShipmentByOrderIdCommand(orderId, request?.Reason), cancellationToken)).ToActionResult(this);
}

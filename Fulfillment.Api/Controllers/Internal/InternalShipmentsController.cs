namespace Fulfillment.Api.Controllers.Internal;

using System;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Api.Extensions;
using Fulfillment.Application.Services.Shipment;
using Fulfillment.Application.Services.Shipping;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/v1/internal/shipments")]
public sealed class InternalShipmentsController : ControllerBase
{
    private readonly IShipmentService _shipmentService;

    public InternalShipmentsController(IShipmentService shipmentService)
    {
        _shipmentService = shipmentService ?? throw new ArgumentNullException(nameof(shipmentService));
    }

    [HttpPost]
    public async Task<IActionResult> CreateShipment(
        [FromBody] CreateShipmentRequest request,
        [FromHeader(Name = "X-Carrier-Code")] string? headerCarrierCode,
        CancellationToken cancellationToken)
    {
        var effectiveRequest = !string.IsNullOrWhiteSpace(headerCarrierCode) && string.IsNullOrWhiteSpace(request.CarrierCode)
            ? request with { CarrierCode = headerCarrierCode }
            : request;
        var result = await _shipmentService.CreateShipmentAsync(effectiveRequest, cancellationToken);
        return result.ToActionResult(this);
    }

    /// <summary>Internal cancel endpoint by order ID (subOrderId) for CommerceService.</summary>
    [HttpPost("order/{orderId:guid}/cancel")]
    public async Task<IActionResult> CancelByOrderId(
        [FromRoute] Guid orderId,
        [FromBody] CancelShipmentRequest? request,
        CancellationToken cancellationToken)
    {
        var result = await _shipmentService.CancelShipmentByOrderIdAsync(orderId, request?.Reason, cancellationToken);
        return result.ToActionResult(this);
    }
}

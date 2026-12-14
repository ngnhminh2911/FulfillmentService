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
    private readonly IShipmentQueryService _shipmentQueryService;

    public InternalShipmentsController(IShipmentService shipmentService, IShipmentQueryService shipmentQueryService)
    {
        _shipmentService = shipmentService ?? throw new ArgumentNullException(nameof(shipmentService));
        _shipmentQueryService = shipmentQueryService ?? throw new ArgumentNullException(nameof(shipmentQueryService));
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

    /// <summary>Internal cancel endpoint by shipment ID.</summary>
    [HttpPost("{id:guid}/cancel")]
    public async Task<IActionResult> CancelById(
        [FromRoute] Guid id,
        [FromBody] CancelShipmentRequest? request,
        CancellationToken cancellationToken)
    {
        var result = await _shipmentService.CancelShipmentAsync(id, request?.Reason, Guid.Empty, isAdmin: true, cancellationToken);
        return result.ToActionResult(this);
    }

    /// <summary>Internal lookup endpoint by order ID for CommerceService reconciliation.</summary>
    [HttpGet("order/{orderId:guid}")]
    public async Task<IActionResult> GetByOrderId(
        [FromRoute] Guid orderId,
        CancellationToken cancellationToken)
    {
        var result = await _shipmentQueryService.GetByOrderIdAsync(orderId, Guid.Empty, isAdminOrStaff: true, cancellationToken);
        return result.ToActionResult(this);
    }

    /// <summary>Internal lookup endpoint by shipment ID.</summary>
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(
        [FromRoute] Guid id,
        CancellationToken cancellationToken)
    {
        var result = await _shipmentQueryService.GetByIdAsync(id, Guid.Empty, isAdminOrStaff: true, cancellationToken);
        return result.ToActionResult(this);
    }

    /// <summary>Internal update recipient endpoint for changing address post-order.</summary>
    [HttpPut("order/{orderId:guid}/recipient")]
    public async Task<IActionResult> UpdateRecipient(
        [FromRoute] Guid orderId,
        [FromBody] UpdateRecipientAddressRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _shipmentService.UpdateRecipientAddressAsync(orderId, request, cancellationToken);
        return result.ToActionResult(this);
    }

    /// <summary>Internal sync status endpoint by order ID.</summary>
    [HttpPost("order/{orderId:guid}/sync-status")]
    public async Task<IActionResult> SyncStatusByOrderId(
        [FromRoute] Guid orderId,
        CancellationToken cancellationToken)
    {
        var result = await _shipmentService.SyncStatusByOrderIdAsync(orderId, cancellationToken);
        return result.ToActionResult(this);
    }

    /// <summary>Internal sync status endpoint by shipment ID.</summary>
    [HttpPost("{id:guid}/sync-status")]
    public async Task<IActionResult> SyncStatusById(
        [FromRoute] Guid id,
        CancellationToken cancellationToken)
    {
        var result = await _shipmentService.SyncStatusAsync(id, Guid.Empty, isAdminOrStaff: true, cancellationToken);
        return result.ToActionResult(this);
    }
}

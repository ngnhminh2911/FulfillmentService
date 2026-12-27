namespace Fulfillment.Api.Controllers.Public;

using System;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Api.Extensions;
using Fulfillment.Api.Filters;
using Fulfillment.Application.Services.Shipment;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/v1/shipments")]
public class ShipmentsController : ControllerBase
{
    private readonly IShipmentService _shipmentService;
    private readonly IShipmentQueryService _shipmentQueryService;
    private readonly IShipmentSimulationService _simulationService;

    public ShipmentsController(
        IShipmentService shipmentService,
        IShipmentQueryService shipmentQueryService,
        IShipmentSimulationService simulationService)
    {
        _shipmentService = shipmentService;
        _shipmentQueryService = shipmentQueryService;
        _simulationService = simulationService;
    }

    /// <summary>
    /// Gets a paginated list of shipments with multi-criteria filtering and seller isolation.
    /// </summary>
    [HttpGet]
    [RequireRole("buyer", "seller", "admin", "staff")]
    public async Task<IActionResult> ListShipments(
        [FromQuery] ShipmentFilterRequest request,
        CancellationToken ct)
    {
        var userId = this.GetUserId() ?? Guid.Empty;
        var result = await _shipmentQueryService.ListShipmentsAsync(request, userId, this.IsAdmin() || this.IsStaff(), ct);
        return result.ToActionResult(this);
    }

    /// <summary>
    /// Generates or retrieves shipping label print token and formatted URL for thermal printing.
    /// </summary>
    [HttpGet("{id:guid}/print-label")]
    [RequireRole("seller", "admin", "staff")]
    public async Task<IActionResult> GetPrintLabel(
        [FromRoute] Guid id,
        [FromQuery] string pageSize = "A5",
        CancellationToken ct = default)
    {
        var userId = this.GetUserId() ?? Guid.Empty;
        var result = await _shipmentService.GetPrintLabelAsync(id, pageSize, userId, this.IsAdmin(), ct);
        return result.ToActionResult(this);
    }

    /// <summary>Gets shipment details by tracking number.</summary>
    [HttpGet("tracking/{trackingNumber}")]
    [RequireRole("buyer", "seller", "admin", "staff")]
    public async Task<IActionResult> GetByTrackingNumber([FromRoute] string trackingNumber, CancellationToken ct)
    {
        var userId = this.GetUserId() ?? Guid.Empty;
        var isAdminOrStaff = this.IsAdmin() || this.IsStaff();
        var result = await _shipmentQueryService.GetByTrackingNumberAsync(trackingNumber, userId, isAdminOrStaff, ct);
        return result.ToActionResult(this);
    }

    /// <summary>Gets shipment details by order ID.</summary>
    [HttpGet("order/{orderId:guid}")]
    [RequireRole("buyer", "seller", "admin", "staff")]
    public async Task<IActionResult> GetByOrderId([FromRoute] Guid orderId, CancellationToken ct)
    {
        var userId = this.GetUserId() ?? Guid.Empty;
        var isAdminOrStaff = this.IsAdmin() || this.IsStaff();
        var result = await _shipmentQueryService.GetByOrderIdAsync(orderId, userId, isAdminOrStaff, ct);
        return result.ToActionResult(this);
    }

    /// <summary>Synchronizes latest shipment status directly from GHN carrier gateway.</summary>
    [HttpPost("{id:guid}/sync-status")]
    [RequireRole("seller", "admin", "staff")]
    public async Task<IActionResult> SyncStatus([FromRoute] Guid id, CancellationToken ct)
    {
        var userId = this.GetUserId() ?? Guid.Empty;
        var isAdminOrStaff = this.IsAdmin() || this.IsStaff();
        var result = await _shipmentService.SyncStatusAsync(id, userId, isAdminOrStaff, ct);
        return result.ToActionResult(this);
    }

    /// <summary>
    /// Simulates courier/shipper status milestone updates in local system (admin webhook simulation).
    /// Updates shipment lifecycle, logs events and audit logs, and dispatches updates to Commerce and Notification services.
    /// </summary>
    [HttpPost("{trackingNumber}/simulate-shipper-status")]
    [RequireRole("admin", "staff")]
    public async Task<IActionResult> SimulateShipperStatus(
        [FromRoute] string? trackingNumber,
        [FromBody] SimulateShipperStatusRequest request,
        CancellationToken ct)
    {
        var result = await _simulationService.SimulateShipperStatusAsync(request, trackingNumber, ct);
        return result.ToActionResult(this);
    }
}

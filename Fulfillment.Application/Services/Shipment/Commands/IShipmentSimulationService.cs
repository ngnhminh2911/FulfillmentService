namespace Fulfillment.Application.Services.Shipment;

using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;

public interface IShipmentSimulationService
{
    /// <summary>
    /// Simulates courier/shipper status milestone updates for sandbox testing.
    /// Updates shipment lifecycle, logs shipment events and audit logs, and dispatches updates to Commerce and Notification services.
    /// </summary>
    Task<Result<SimulateShipperStatusResponse>> SimulateShipperStatusAsync(
        SimulateShipperStatusRequest request,
        string? trackingNumber = null,
        CancellationToken cancellationToken = default);
}

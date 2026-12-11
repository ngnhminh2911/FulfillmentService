namespace Fulfillment.Application.Services.Inventory;

using System.Threading;
using System.Threading.Tasks;

public interface IInventoryReservationService
{
    Task<InventoryReservationResponse> CreateReservationAsync(CreateReservationRequest request, CancellationToken cancellationToken = default);

    Task<InventoryReservationResponse> CommitReservationAsync(string referenceId, CancellationToken cancellationToken = default);

    Task<InventoryReservationResponse> ReleaseReservationAsync(string referenceId, string? reason = null, CancellationToken cancellationToken = default);

    Task<ReleaseReservationResponse> ReleasePartialReservationAsync(string referenceId, ReleaseReservationItemsRequest request, CancellationToken cancellationToken = default);

    Task<BatchReleaseReservationsResponse> BatchReleaseReservationsAsync(BatchReleaseReservationsRequest request, CancellationToken cancellationToken = default);

    Task<int> AutoExpireReservationsAsync(CancellationToken cancellationToken = default);
}

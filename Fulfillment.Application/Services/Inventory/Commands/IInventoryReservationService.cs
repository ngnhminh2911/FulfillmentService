namespace Fulfillment.Application.Services.Inventory;

using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;

public interface IInventoryReservationService
{
    Task<Result<InventoryReservationResponse>> CreateReservationAsync(CreateReservationRequest request, CancellationToken cancellationToken = default);

    Task<Result<InventoryReservationResponse>> CommitReservationAsync(string referenceId, CancellationToken cancellationToken = default);

    Task<Result<InventoryReservationResponse>> ReleaseReservationAsync(string referenceId, string? reason = null, CancellationToken cancellationToken = default);

    Task<Result<ReleaseReservationResponse>> ReleasePartialReservationAsync(string referenceId, ReleaseReservationItemsRequest request, CancellationToken cancellationToken = default);

    Task<Result<BatchReleaseReservationsResponse>> BatchReleaseReservationsAsync(BatchReleaseReservationsRequest request, CancellationToken cancellationToken = default);

    Task<Result<int>> AutoExpireReservationsAsync(CancellationToken cancellationToken = default);
}

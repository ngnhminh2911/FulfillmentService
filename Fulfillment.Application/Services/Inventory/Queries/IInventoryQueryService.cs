namespace Fulfillment.Application.Services.Inventory;

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

public interface IInventoryQueryService
{
    Task<InventoryItemResponse?> GetBySkuIdAsync(Guid skuId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<InventoryItemResponse>> GetByListSkuAsync(IReadOnlyList<Guid> skuIds, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<LowStockAlertItemResponse>> GetLowStockAlertsAsync(Guid? warehouseId, Guid currentUserId, bool isAdmin = false, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DeadStockAlertItemResponse>> GetDeadStockAlertsAsync(Guid? warehouseId, int daysThreshold, Guid currentUserId, bool isAdmin = false, CancellationToken cancellationToken = default);

    Task<InventoryAnalyticsResponse> GetAnalyticsAsync(InventoryAnalyticsFilterRequest request, Guid currentUserId, bool isAdmin = false, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<InventoryLedgerResponse>> GetLedgersBySkuIdAsync(
        Guid skuId,
        Guid currentUserId = default,
        bool isAdmin = false,
        CancellationToken cancellationToken = default);

    Task<InventoryLedgerPagedResponse> GetLedgersAsync(
        InventoryLedgerFilterRequest request,
        Guid currentUserId,
        bool isAdmin = false,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<InventoryLedgerResponse>> GetLedgersByReferenceAsync(
        string referenceType,
        string referenceId,
        Guid currentUserId,
        bool isAdmin = false,
        CancellationToken cancellationToken = default);
}

namespace Fulfillment.Application.Services.Inventory;

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;

public interface IInventoryQueryService
{
    Task<Result<InventoryItemResponse>> GetBySkuIdAsync(Guid skuId, CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<InventoryItemResponse>>> GetByListSkuAsync(IReadOnlyList<Guid> skuIds, CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<LowStockAlertItemResponse>>> GetLowStockAlertsAsync(Guid? warehouseId, Guid currentUserId, bool isAdmin = false, CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<DeadStockAlertItemResponse>>> GetDeadStockAlertsAsync(Guid? warehouseId, int daysThreshold, Guid currentUserId, bool isAdmin = false, CancellationToken cancellationToken = default);

    Task<Result<InventoryAnalyticsResponse>> GetAnalyticsAsync(InventoryAnalyticsFilterRequest request, Guid currentUserId, bool isAdmin = false, CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<InventoryLedgerResponse>>> GetLedgersBySkuIdAsync(
        Guid skuId,
        Guid currentUserId = default,
        bool isAdmin = false,
        CancellationToken cancellationToken = default);

    Task<Result<InventoryLedgerPagedResponse>> GetLedgersAsync(
        InventoryLedgerFilterRequest request,
        Guid currentUserId,
        bool isAdmin = false,
        CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<InventoryLedgerResponse>>> GetLedgersByReferenceAsync(
        string referenceType,
        string referenceId,
        Guid currentUserId,
        bool isAdmin = false,
        CancellationToken cancellationToken = default);
}

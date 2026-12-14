namespace Fulfillment.Application.Services.Inventory;

using System;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;

public interface IInventoryStockService
{
    Task<Result<InventoryItemResponse>> DeclareInventoryAsync(DeclareInventoryRequest request, CancellationToken cancellationToken = default);

    Task<Result<InventoryItemResponse>> DeclareInventoryAsync(DeclareInventoryRequest request, Guid currentUserId, bool isAdmin = false, CancellationToken cancellationToken = default);

    Task<Result<AdjustInventoryResponse>> AdjustInventoryAsync(AdjustInventoryRequest request, CancellationToken cancellationToken = default);

    Task<Result<AdjustInventoryResponse>> AdjustInventoryAsync(AdjustInventoryRequest request, Guid currentUserId, bool isAdmin = false, CancellationToken cancellationToken = default);

    Task<Result<BatchAdjustInventoryResponse>> BatchAdjustInventoryAsync(BatchAdjustInventoryRequest request, CancellationToken cancellationToken = default);

    Task<Result<BatchAdjustInventoryResponse>> BatchAdjustInventoryAsync(BatchAdjustInventoryRequest request, Guid currentUserId, bool isAdmin = false, CancellationToken cancellationToken = default);

    Task<Result<InventoryItemResponse>> UpdateThresholdAsync(Guid skuId, UpdateStockThresholdRequest request, Guid currentUserId, bool isAdmin = false, CancellationToken cancellationToken = default);

    Task<Result<InventoryLedgerResponse>> RecordLedgerEntryAsync(RecordLedgerRequest request, CancellationToken cancellationToken = default);
}

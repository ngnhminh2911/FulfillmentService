namespace Fulfillment.Application.Services.Inventory;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Extensions;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Interfaces;
using Fulfillment.Domain.Entities;
using Fulfillment.Domain.Enums;
using Fulfillment.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

public sealed class InventoryStockService : IInventoryStockService
{
    private readonly IFulfillmentDbContext _dbContext;
    private readonly IConcurrencyLockService? _lockService;

    public InventoryStockService(
        IFulfillmentDbContext dbContext,
        IConcurrencyLockService? lockService = null)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _lockService = lockService;
    }

    public Task<Result<InventoryItemResponse>> DeclareInventoryAsync(DeclareInventoryRequest request, CancellationToken cancellationToken = default)
        => DeclareInventoryAsync(request, Guid.Empty, isAdmin: true, cancellationToken);

    public async Task<Result<InventoryItemResponse>> DeclareInventoryAsync(DeclareInventoryRequest request, Guid currentUserId, bool isAdmin = false, CancellationToken cancellationToken = default)
    {
        using var _ = _lockService != null
            ? await _lockService.AcquireLockAsync($"inv:sku:{request.SkuId}", cancellationToken: cancellationToken)
            : null;

        var warehouse = await _dbContext.Warehouses
            .FirstOrDefaultAsync(w => w.Id == request.WarehouseId, cancellationToken);

        if (warehouse is null)
            return Error.NotFound("WAREHOUSE_NOT_FOUND", $"Warehouse with ID '{request.WarehouseId}' was not found.");

        var accessResult = warehouse.EnsureAccessibleBy(
            currentUserId,
            isAdmin,
            "You do not have permission to manage inventory in this warehouse.");
        if (accessResult.IsFailure)
            return accessResult.Error;

        var existing = await _dbContext.InventoryItems
            .FirstOrDefaultAsync(i => i.SkuId == request.SkuId && i.WarehouseId == request.WarehouseId, cancellationToken);

        if (existing != null)
            return InventoryMapper.ToResponse(existing);

        var item = InventoryItem.Create(request.SkuId, request.WarehouseId, request.Quantity);

        _dbContext.InventoryItems.Add(item);

        if (request.Quantity > 0)
        {
            var ledger = InventoryLedger.Create(
                item.Id,
                InventoryMovementType.Initial.ToString().ToUpperInvariant(),
                request.Quantity,
                note: request.Note ?? "Initial inventory declaration.");
            ledger.InventoryItem = item;

            _dbContext.InventoryLedgers.Add(ledger);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        return InventoryMapper.ToResponse(item);
    }

    public Task<Result<AdjustInventoryResponse>> AdjustInventoryAsync(AdjustInventoryRequest request, CancellationToken cancellationToken = default)
        => AdjustInventoryAsync(request, Guid.Empty, isAdmin: true, cancellationToken);

    public async Task<Result<AdjustInventoryResponse>> AdjustInventoryAsync(AdjustInventoryRequest request, Guid currentUserId, bool isAdmin = false, CancellationToken cancellationToken = default)
    {
        using var _ = _lockService != null
            ? await _lockService.AcquireLockAsync($"inv:sku:{request.SkuId}", cancellationToken: cancellationToken)
            : null;

        var validation = ValidateAdjustmentParameters(request.Type, request.Quantity);
        if (validation.IsFailure)
            return validation.Error;

        var warehouseResult = await ResolveWarehouseForAdjustmentAsync(request.WarehouseId, currentUserId, isAdmin, cancellationToken);
        if (warehouseResult.IsFailure)
            return warehouseResult.Error;

        var warehouse = warehouseResult.Value;
        InventoryItem? existingItem = warehouse != null
            ? await _dbContext.InventoryItems.FirstOrDefaultAsync(i => i.SkuId == request.SkuId && i.WarehouseId == warehouse.Id, cancellationToken)
            : await _dbContext.InventoryItems.FirstOrDefaultAsync(i => i.SkuId == request.SkuId, cancellationToken);

        var adjustmentResult = ApplyAdjustment(existingItem, request.SkuId, request.Type, request.Quantity, request.Note);
        if (adjustmentResult.IsFailure)
            return adjustmentResult.Error;

        var (item, ledger) = adjustmentResult.Value;
        await _dbContext.SaveChangesAsync(cancellationToken);

        return InventoryMapper.ToAdjustResponse(item, ledger.Id);
    }

    public Task<Result<BatchAdjustInventoryResponse>> BatchAdjustInventoryAsync(BatchAdjustInventoryRequest request, CancellationToken cancellationToken = default)
        => BatchAdjustInventoryAsync(request, Guid.Empty, isAdmin: true, cancellationToken);

    public async Task<Result<BatchAdjustInventoryResponse>> BatchAdjustInventoryAsync(BatchAdjustInventoryRequest request, Guid currentUserId, bool isAdmin = false, CancellationToken cancellationToken = default)
    {
        if (request.Items == null || request.Items.Count == 0)
            return Error.Validation("VAL_INVALID_INPUT", "At least one inventory adjustment item is required.");

        var lockKeys = request.Items.Select(x => $"inv:sku:{x.SkuId}");
        using var _ = _lockService != null
            ? await _lockService.AcquireLocksAsync(lockKeys, cancellationToken: cancellationToken)
            : null;

        foreach (var entry in request.Items)
        {
            var validation = ValidateAdjustmentParameters(entry.Type, entry.Quantity);
            if (validation.IsFailure)
                return validation.Error;
        }

        var warehouseResult = await ResolveWarehouseForAdjustmentAsync(request.WarehouseId, currentUserId, isAdmin, cancellationToken);
        if (warehouseResult.IsFailure)
            return warehouseResult.Error;

        var warehouse = warehouseResult.Value;
        var distinctSkuIds = request.Items.Select(x => x.SkuId).Distinct().ToList();
        var itemQuery = _dbContext.InventoryItems.Where(i => distinctSkuIds.Contains(i.SkuId));
        if (warehouse != null)
            itemQuery = itemQuery.Where(i => i.WarehouseId == warehouse.Id);

        var existingItems = await itemQuery.ToListAsync(cancellationToken);
        var itemsBySku = existingItems
            .GroupBy(i => i.SkuId)
            .ToDictionary(g => g.Key, g => g.First());

        var responses = new List<AdjustInventoryResponse>(request.Items.Count);
        var resolvedWarehouseId = warehouse?.Id ?? Guid.Empty;

        foreach (var entry in request.Items)
        {
            itemsBySku.TryGetValue(entry.SkuId, out var existingItem);
            var effectiveNote = !string.IsNullOrWhiteSpace(entry.Note) ? entry.Note : request.Note;

            var adjustmentResult = ApplyAdjustment(existingItem, entry.SkuId, entry.Type, entry.Quantity, effectiveNote);
            if (adjustmentResult.IsFailure)
                return adjustmentResult.Error;

            var (item, ledger) = adjustmentResult.Value;
            itemsBySku[entry.SkuId] = item;

            if (resolvedWarehouseId == Guid.Empty)
                resolvedWarehouseId = item.WarehouseId;

            responses.Add(InventoryMapper.ToAdjustResponse(item, ledger.Id));
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        return new BatchAdjustInventoryResponse(
            resolvedWarehouseId,
            responses.Count,
            responses);
    }

    public async Task<Result<InventoryItemResponse>> UpdateThresholdAsync(
        Guid skuId,
        UpdateStockThresholdRequest request,
        Guid currentUserId,
        bool isAdmin = false,
        CancellationToken cancellationToken = default)
    {
        var item = await _dbContext.InventoryItems
            .Include(i => i.Warehouse)
            .FirstOrDefaultAsync(i => i.SkuId == skuId, cancellationToken);

        if (item is null)
            return Error.NotFound("INVENTORY_NOT_FOUND", $"InventoryItem for SKU with ID '{skuId}' was not found.");

        var accessResult = item.Warehouse.EnsureAccessibleBy(
            currentUserId,
            isAdmin,
            "You do not have permission to configure stock thresholds for this item.");
        if (accessResult.IsFailure)
            return accessResult.Error;

        item.MinStockThreshold = request.MinStockThreshold;
        if (request.IsLowStockAlertEnabled.HasValue)
            item.IsLowStockAlertEnabled = request.IsLowStockAlertEnabled.Value;
        item.UpdatedAt = DateTimeOffset.UtcNow;

        await _dbContext.SaveChangesAsync(cancellationToken);
        return InventoryMapper.ToResponse(item);
    }

    public async Task<Result<InventoryLedgerResponse>> RecordLedgerEntryAsync(RecordLedgerRequest request, CancellationToken cancellationToken = default)
    {
        var item = await _dbContext.InventoryItems
            .Include(i => i.Warehouse)
            .FirstOrDefaultAsync(i => i.SkuId == request.SkuId, cancellationToken);

        if (item is null)
            return Error.NotFound("INVENTORY_NOT_FOUND", $"InventoryItem for SKU with ID '{request.SkuId}' was not found.");

        var ledger = InventoryLedger.Create(
            item.Id,
            request.MovementType,
            request.Quantity,
            referenceType: request.ReferenceType,
            referenceId: request.ReferenceId,
            note: request.Note,
            reservationId: request.ReservationId);

        _dbContext.InventoryLedgers.Add(ledger);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return InventoryMapper.ToLedgerResponse(ledger, request.SkuId, item.WarehouseId, item.Warehouse?.Name);
    }

    private async Task<Result<Warehouse?>> ResolveWarehouseForAdjustmentAsync(
        Guid? requestedWarehouseId,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken cancellationToken)
    {
        if (requestedWarehouseId.HasValue && requestedWarehouseId.Value != Guid.Empty)
        {
            var warehouse = await _dbContext.Warehouses
                .FirstOrDefaultAsync(w => w.Id == requestedWarehouseId.Value, cancellationToken);

            if (warehouse is null)
                return Error.NotFound("WAREHOUSE_NOT_FOUND", $"Warehouse with ID '{requestedWarehouseId.Value}' was not found.");

            var accessResult = warehouse.EnsureAccessibleBy(
                currentUserId,
                isAdmin,
                "You do not have permission to manage inventory in this warehouse.");
            if (accessResult.IsFailure)
                return accessResult.Error;

            return Result.Success<Warehouse?>(warehouse);
        }

        if (!isAdmin && currentUserId != Guid.Empty)
        {
            var sellerWarehouse = await _dbContext.Warehouses
                .FirstOrDefaultAsync(w => w.SellerId == currentUserId && w.IsActive, cancellationToken);

            return sellerWarehouse is null
                ? Error.NotFound("WAREHOUSE_NOT_FOUND", "No active warehouse found for your seller account.")
                : Result.Success<Warehouse?>(sellerWarehouse);
        }

        return Result.Success<Warehouse?>(null);
    }

    private Result<(InventoryItem Item, InventoryLedger Ledger)> ApplyAdjustment(
        InventoryItem? existingItem,
        Guid skuId,
        InventoryAdjustmentType type,
        int quantity,
        string? note)
    {
        if (existingItem is null)
            return Error.Validation("SKU_NOT_INITIALIZED", $"SKU '{skuId}' has not been declared or approved by CatalogService.");

        try
        {
            existingItem.Adjust(quantity);
        }
        catch (InsufficientInventoryException ex)
        {
            return Error.Validation("INSUFFICIENT_STOCK", ex.Message);
        }
        catch (BusinessRuleValidationException ex)
        {
            return new Error(ex.ErrorCode ?? "BUSINESS_RULE_VIOLATION", ex.Message, ex.StatusCode);
        }

        var movementType = type switch
        {
            InventoryAdjustmentType.Intake => InventoryMovementType.Intake.ToString().ToUpperInvariant(),
            InventoryAdjustmentType.Adjust => InventoryMovementType.Adjust.ToString().ToUpperInvariant(),
            _ => null
        };

        if (movementType is null)
            return Error.Validation("BUSINESS_RULE_VIOLATION", "Unsupported adjustment type.");

        var ledger = InventoryLedger.Create(
            existingItem.Id,
            movementType,
            quantity,
            note: note);
        ledger.InventoryItem = existingItem;

        _dbContext.InventoryLedgers.Add(ledger);

        return (existingItem, ledger);
    }

    private static Result ValidateAdjustmentParameters(InventoryAdjustmentType type, int quantity)
    {
        if (type == InventoryAdjustmentType.Intake && quantity <= 0)
            return Result.Failure(Error.Validation("BUSINESS_RULE_VIOLATION", "Quantity for INTAKE must be greater than zero."));

        if (type == InventoryAdjustmentType.Adjust && quantity == 0)
            return Result.Failure(Error.Validation("BUSINESS_RULE_VIOLATION", "Quantity for ADJUST cannot be zero."));

        return Result.Success();
    }
}

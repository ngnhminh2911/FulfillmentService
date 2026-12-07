namespace Fulfillment.Application.Services.Inventory;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common;
using Fulfillment.Application.Common.Models;
using Fulfillment.Application.Exceptions;
using Fulfillment.Application.Interfaces;
using Fulfillment.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

public sealed class InventoryQueryService : IInventoryQueryService
{
    private readonly IFulfillmentDbContext _dbContext;

    public InventoryQueryService(IFulfillmentDbContext dbContext)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    public async Task<InventoryItemResponse?> GetBySkuIdAsync(Guid skuId, CancellationToken cancellationToken = default)
    {
        var item = await _dbContext.InventoryItems
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.SkuId == skuId, cancellationToken);

        return item == null ? null : InventoryHelpers.ToResponse(item);
    }

    public async Task<IReadOnlyList<InventoryItemResponse>> GetByListSkuAsync(IReadOnlyList<Guid> skuIds, CancellationToken cancellationToken = default)
    {
        if (skuIds == null || skuIds.Count == 0)
        {
            return Array.Empty<InventoryItemResponse>();
        }

        var distinctSkuIds = skuIds.Distinct().ToList();

        var items = await _dbContext.InventoryItems
            .AsNoTracking()
            .Where(i => distinctSkuIds.Contains(i.SkuId))
            .ToListAsync(cancellationToken);

        return items.Select(InventoryHelpers.ToResponse).ToList();
    }

    public async Task<IReadOnlyList<LowStockAlertItemResponse>> GetLowStockAlertsAsync(
        Guid? warehouseId,
        Guid currentUserId,
        bool isAdmin = false,
        CancellationToken cancellationToken = default)
    {
        var effectiveWarehouseId = await InventoryHelpers.ResolveEffectiveWarehouseIdAsync(_dbContext, warehouseId, currentUserId, isAdmin, cancellationToken);

        return await _dbContext.InventoryItems
            .AsNoTracking()
            .Where(i => i.WarehouseId == effectiveWarehouseId &&
                        i.IsLowStockAlertEnabled &&
                        (i.AvailableQuantity ?? i.TotalQuantity) <= i.MinStockThreshold)
            .OrderBy(i => i.AvailableQuantity ?? i.TotalQuantity)
            .Select(i => new LowStockAlertItemResponse(
                i.SkuId,
                i.WarehouseId,
                i.AvailableQuantity ?? i.TotalQuantity,
                i.TotalQuantity,
                i.ReservedQuantity,
                i.MinStockThreshold,
                i.LastMovementAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<DeadStockAlertItemResponse>> GetDeadStockAlertsAsync(
        Guid? warehouseId,
        int daysThreshold,
        Guid currentUserId,
        bool isAdmin = false,
        CancellationToken cancellationToken = default)
    {
        var effectiveWarehouseId = await InventoryHelpers.ResolveEffectiveWarehouseIdAsync(_dbContext, warehouseId, currentUserId, isAdmin, cancellationToken);
        var effectiveDays = daysThreshold > 0 ? daysThreshold : 30;
        var cutoffDate = DateTimeOffset.UtcNow.AddDays(-effectiveDays);

        return await _dbContext.InventoryItems
            .AsNoTracking()
            .Where(i => i.WarehouseId == effectiveWarehouseId &&
                        (i.AvailableQuantity ?? i.TotalQuantity) > 0 &&
                        i.LastMovementAt <= cutoffDate)
            .OrderBy(i => i.LastMovementAt)
            .Select(i => new DeadStockAlertItemResponse(
                i.SkuId,
                i.WarehouseId,
                i.AvailableQuantity ?? i.TotalQuantity,
                i.TotalQuantity,
                i.LastMovementAt,
                (int)(DateTimeOffset.UtcNow - i.LastMovementAt).TotalDays))
            .ToListAsync(cancellationToken);
    }

    public async Task<InventoryAnalyticsResponse> GetAnalyticsAsync(
        InventoryAnalyticsFilterRequest request,
        Guid currentUserId,
        bool isAdmin = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var effectiveWarehouseId = await InventoryHelpers.ResolveEffectiveWarehouseIdAsync(_dbContext, request.WarehouseId, currentUserId, isAdmin, cancellationToken);

        var query = _dbContext.InventoryItems
            .AsNoTracking()
            .Where(i => i.WarehouseId == effectiveWarehouseId);

        if (request.SkuIds != null && request.SkuIds.Count > 0)
        {
            query = query.Where(i => request.SkuIds.Contains(i.SkuId));
        }

        if (request.FromDate.HasValue)
        {
            query = query.Where(i => i.UpdatedAt >= request.FromDate.Value);
        }

        if (request.ToDate.HasValue)
        {
            query = query.Where(i => i.UpdatedAt <= request.ToDate.Value);
        }

        var allItems = await query.ToListAsync(cancellationToken);
        var deadStockCutoff = DateTimeOffset.UtcNow.AddDays(-30);

        var summary = new InventoryAnalyticsSummaryResponse(
            TotalItems: allItems.Count,
            TotalStockQuantity: allItems.Sum(i => i.TotalQuantity),
            TotalAvailableQuantity: allItems.Sum(i => i.AvailableQuantity ?? i.TotalQuantity),
            TotalReservedQuantity: allItems.Sum(i => i.ReservedQuantity),
            TotalSoldQuantity: allItems.Sum(i => i.SoldQuantity),
            LowStockCount: allItems.Count(i => i.IsLowStock),
            DeadStockCount: allItems.Count(i => (i.AvailableQuantity ?? i.TotalQuantity) > 0 && i.LastMovementAt <= deadStockCutoff));

        var isAsc = string.Equals(request.SortDirection, "asc", StringComparison.OrdinalIgnoreCase);
        var sortedQuery = request.SortBy?.ToLowerInvariant() switch
        {
            "sold_quantity" => isAsc ? query.OrderBy(i => i.SoldQuantity) : query.OrderByDescending(i => i.SoldQuantity),
            "available_quantity" => isAsc ? query.OrderBy(i => i.AvailableQuantity ?? i.TotalQuantity) : query.OrderByDescending(i => i.AvailableQuantity ?? i.TotalQuantity),
            "total_quantity" => isAsc ? query.OrderBy(i => i.TotalQuantity) : query.OrderByDescending(i => i.TotalQuantity),
            "last_movement_at" => isAsc ? query.OrderBy(i => i.LastMovementAt) : query.OrderByDescending(i => i.LastMovementAt),
            _ => isAsc ? query.OrderBy(i => i.UpdatedAt) : query.OrderByDescending(i => i.UpdatedAt)
        };

        var (safePage, safePageSize) = PaginationConstants.Normalize(request.Page, request.PageSize);
        var pagedItems = sortedQuery
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .Select(i => InventoryHelpers.ToResponse(i))
            .ToList();

        var pagedData = new PagedData<InventoryItemResponse>(
            pagedItems,
            PaginationMetadata.Create(safePage, safePageSize, allItems.Count));

        return new InventoryAnalyticsResponse(summary, pagedData);
    }

    public async Task<IReadOnlyList<InventoryLedgerResponse>> GetLedgersBySkuIdAsync(
        Guid skuId,
        Guid currentUserId = default,
        bool isAdmin = false,
        CancellationToken cancellationToken = default)
    {
        var item = await _dbContext.InventoryItems
            .AsNoTracking()
            .Include(i => i.Warehouse)
            .FirstOrDefaultAsync(i => i.SkuId == skuId, cancellationToken)
            ?? throw new EntityNotFoundException("INVENTORY_NOT_FOUND", "InventoryItem for SKU", skuId);

        if (!isAdmin && currentUserId != Guid.Empty && item.Warehouse?.SellerId != currentUserId)
        {
            throw new BusinessRuleValidationException("FORBIDDEN", "You do not have permission to view ledgers for this SKU.", 403);
        }

        var ledgers = await _dbContext.InventoryLedgers
            .AsNoTracking()
            .Where(l => l.InventoryItemId == item.Id)
            .OrderByDescending(l => l.CreatedAt)
            .ToListAsync(cancellationToken);

        return ledgers.Select(l => new InventoryLedgerResponse(
            l.Id,
            skuId,
            l.MovementType,
            l.Quantity,
            l.ReservationId,
            l.ReferenceType,
            l.ReferenceId,
            l.Note,
            l.CreatedAt,
            item.WarehouseId,
            item.Warehouse?.Name)).ToList();
    }

    public async Task<InventoryLedgerPagedResponse> GetLedgersAsync(
        InventoryLedgerFilterRequest request,
        Guid currentUserId,
        bool isAdmin = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var effectiveWarehouseId = await InventoryHelpers.ResolveEffectiveWarehouseIdAsync(_dbContext, request.WarehouseId, currentUserId, isAdmin, cancellationToken);
        var warehouse = await _dbContext.Warehouses
            .AsNoTracking()
            .FirstOrDefaultAsync(w => w.Id == effectiveWarehouseId, cancellationToken);

        var warehouseName = warehouse?.Name;
        var query = InventoryHelpers.BuildLedgerQuery(_dbContext, request, effectiveWarehouseId);

        var summaryData = await query
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Inbound = g.Where(x => x.Quantity > 0).Sum(x => (int?)x.Quantity) ?? 0,
                Outbound = g.Where(x => x.Quantity < 0).Sum(x => (int?)x.Quantity) ?? 0,
                TotalCount = g.Count()
            })
            .FirstOrDefaultAsync(cancellationToken);

        var summary = new InventoryLedgerSummaryResponse(
            TotalInboundQuantity: summaryData?.Inbound ?? 0,
            TotalOutboundQuantity: summaryData?.Outbound ?? 0,
            NetChange: (summaryData?.Inbound ?? 0) + (summaryData?.Outbound ?? 0),
            TotalTransactions: summaryData?.TotalCount ?? 0);

        var page = request.Page < 1 ? 1 : request.Page;
        var pageSize = request.PageSize < 1 ? 20 : (request.PageSize > 100 ? 100 : request.PageSize);
        var totalCount = summary.TotalTransactions;

        var items = await query
            .OrderByDescending(l => l.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(l => new InventoryLedgerResponse(
                l.Id,
                l.InventoryItem!.SkuId,
                l.MovementType,
                l.Quantity,
                l.ReservationId,
                l.ReferenceType,
                l.ReferenceId,
                l.Note,
                l.CreatedAt,
                l.InventoryItem.WarehouseId,
                l.InventoryItem.Warehouse != null ? l.InventoryItem.Warehouse.Name : warehouseName))
            .ToListAsync(cancellationToken);

        var pagedData = new PagedData<InventoryLedgerResponse>(items, PaginationMetadata.Create(page, pageSize, totalCount));
        return new InventoryLedgerPagedResponse(summary, pagedData);
    }

    public async Task<IReadOnlyList<InventoryLedgerResponse>> GetLedgersByReferenceAsync(
        string referenceType,
        string referenceId,
        Guid currentUserId,
        bool isAdmin = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(referenceType);
        ArgumentException.ThrowIfNullOrWhiteSpace(referenceId);

        var normRefType = referenceType.Trim().ToUpperInvariant();
        var normRefId = referenceId.Trim();

        var query = _dbContext.InventoryLedgers
            .AsNoTracking()
            .Include(l => l.InventoryItem)
            .ThenInclude(i => i!.Warehouse)
            .Where(l => l.ReferenceType == normRefType && l.ReferenceId == normRefId);

        if (!isAdmin && currentUserId != Guid.Empty)
        {
            query = query.Where(l => l.InventoryItem != null && l.InventoryItem.Warehouse != null && l.InventoryItem.Warehouse.SellerId == currentUserId);
        }

        var ledgers = await query
            .OrderByDescending(l => l.CreatedAt)
            .ToListAsync(cancellationToken);

        return ledgers.Select(l => new InventoryLedgerResponse(
            l.Id,
            l.InventoryItem!.SkuId,
            l.MovementType,
            l.Quantity,
            l.ReservationId,
            l.ReferenceType,
            l.ReferenceId,
            l.Note,
            l.CreatedAt,
            l.InventoryItem.WarehouseId,
            l.InventoryItem.Warehouse?.Name)).ToList();
    }
}

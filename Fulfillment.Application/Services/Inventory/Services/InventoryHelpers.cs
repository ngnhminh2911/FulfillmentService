namespace Fulfillment.Application.Services.Inventory;

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Exceptions;
using Fulfillment.Application.Interfaces;
using Fulfillment.Domain.Entities;
using Fulfillment.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

internal static class InventoryHelpers
{
    public static InventoryItemResponse ToResponse(InventoryItem item) =>
        new InventoryItemResponse(
            item.Id,
            item.SkuId,
            item.WarehouseId,
            item.TotalQuantity,
            item.ReservedQuantity,
            item.AvailableQuantity ?? item.TotalQuantity,
            item.UpdatedAt,
            item.SoldQuantity,
            item.MinStockThreshold,
            item.IsLowStockAlertEnabled,
            item.IsLowStock,
            item.LastMovementAt);

    public static async Task<Guid> ResolveEffectiveWarehouseIdAsync(
        IFulfillmentDbContext dbContext,
        Guid? requestedWarehouseId,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken cancellationToken)
    {
        if (requestedWarehouseId.HasValue && requestedWarehouseId.Value != Guid.Empty)
        {
            var warehouse = await dbContext.Warehouses
                .AsNoTracking()
                .FirstOrDefaultAsync(w => w.Id == requestedWarehouseId.Value, cancellationToken)
                ?? throw new EntityNotFoundException("WAREHOUSE_NOT_FOUND", "Warehouse", requestedWarehouseId.Value);

            if (!isAdmin && currentUserId != Guid.Empty && warehouse.SellerId != currentUserId)
            {
                throw new BusinessRuleValidationException("FORBIDDEN", "You do not have permission to access inventory for this warehouse.", 403);
            }

            return warehouse.Id;
        }

        if (currentUserId != Guid.Empty)
        {
            var sellerWarehouse = await dbContext.Warehouses
                .AsNoTracking()
                .FirstOrDefaultAsync(w => w.SellerId == currentUserId && w.IsActive, cancellationToken)
                ?? throw new BusinessRuleValidationException("WAREHOUSE_NOT_FOUND", "No active warehouse found for current seller.", 404);

            return sellerWarehouse.Id;
        }

        var defaultWarehouse = await dbContext.Warehouses
            .AsNoTracking()
            .FirstOrDefaultAsync(w => w.IsActive, cancellationToken)
            ?? throw new BusinessRuleValidationException("WAREHOUSE_NOT_FOUND", "No active warehouse available.", 404);

        return defaultWarehouse.Id;
    }

    public static IQueryable<InventoryLedger> BuildLedgerQuery(
        IFulfillmentDbContext dbContext,
        InventoryLedgerFilterRequest request,
        Guid effectiveWarehouseId)
    {
        var query = dbContext.InventoryLedgers
            .AsNoTracking()
            .Include(l => l.InventoryItem)
            .ThenInclude(i => i!.Warehouse)
            .Where(l => l.InventoryItem != null && l.InventoryItem.WarehouseId == effectiveWarehouseId);

        if (request.SkuId.HasValue && request.SkuId.Value != Guid.Empty)
        {
            query = query.Where(l => l.InventoryItem!.SkuId == request.SkuId.Value);
        }

        if (request.SkuIds != null && request.SkuIds.Count > 0)
        {
            query = query.Where(l => request.SkuIds.Contains(l.InventoryItem!.SkuId));
        }

        if (!string.IsNullOrWhiteSpace(request.MovementType))
        {
            var normMovement = request.MovementType.Trim().ToUpperInvariant();
            query = query.Where(l => l.MovementType == normMovement);
        }

        if (!string.IsNullOrWhiteSpace(request.ReferenceType))
        {
            var normRefType = request.ReferenceType.Trim().ToUpperInvariant();
            query = query.Where(l => l.ReferenceType == normRefType);
        }

        if (!string.IsNullOrWhiteSpace(request.ReferenceId))
        {
            var normRefId = request.ReferenceId.Trim();
            query = query.Where(l => l.ReferenceId != null && l.ReferenceId.Contains(normRefId));
        }

        if (request.FromDate.HasValue)
        {
            query = query.Where(l => l.CreatedAt >= request.FromDate.Value);
        }

        if (request.ToDate.HasValue)
        {
            query = query.Where(l => l.CreatedAt <= request.ToDate.Value);
        }

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var keyword = request.Search.Trim().ToLower();
            query = query.Where(l =>
                (l.Note != null && l.Note.ToLower().Contains(keyword)) ||
                (l.ReferenceId != null && l.ReferenceId.ToLower().Contains(keyword)));
        }

        return query;
    }
}

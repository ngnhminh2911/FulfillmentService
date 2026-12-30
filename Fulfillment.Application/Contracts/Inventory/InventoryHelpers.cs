namespace Fulfillment.Application.Contracts.Inventory;

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Extensions;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Interfaces;
using Fulfillment.Domain.Entities;
using Microsoft.EntityFrameworkCore;

internal static class InventoryHelpers
{
    public static async Task<Result<Guid>> ResolveEffectiveWarehouseIdAsync(
        IFulfillmentDbContext dbContext,
        Guid? requestedWarehouseId,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken cancellationToken)
    {
        if (requestedWarehouseId.HasValue && requestedWarehouseId.Value != Guid.Empty)
        {
            var warehouseResult = await dbContext.FindOrFailureAsync<Warehouse>(
                w => w.Id == requestedWarehouseId.Value,
                Error.NotFound("WAREHOUSE_NOT_FOUND", $"Warehouse with ID '{requestedWarehouseId.Value}' was not found."),
                asNoTracking: true,
                cancellationToken);
            if (warehouseResult.IsFailure)
                return warehouseResult.Error;

            var warehouse = warehouseResult.Value;
            var accessResult = warehouse.EnsureAccessibleBy(
                currentUserId,
                isAdmin,
                "You do not have permission to access inventory for this warehouse.");
            if (accessResult.IsFailure)
                return accessResult.Error;

            return warehouse.Id;
        }

        if (currentUserId != Guid.Empty)
        {
            var sellerWarehouseResult = await dbContext.FindOrFailureAsync<Warehouse>(
                w => w.SellerId == currentUserId && w.IsActive,
                Error.NotFound("WAREHOUSE_NOT_FOUND", "No active warehouse found for current seller."),
                asNoTracking: true,
                cancellationToken);

            return sellerWarehouseResult.Map(w => w.Id);
        }

        var defaultWarehouseResult = await dbContext.FindOrFailureAsync<Warehouse>(
            w => w.IsActive,
            Error.NotFound("WAREHOUSE_NOT_FOUND", "No active warehouse available."),
            asNoTracking: true,
            cancellationToken);

        return defaultWarehouseResult.Map(w => w.Id);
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

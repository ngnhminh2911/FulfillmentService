namespace Fulfillment.Application.Features.Inventories.Queries.GetInventoryLedgers;

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Extensions;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Interfaces;
using Fulfillment.Application.Contracts.Inventory;
using MediatR;
using Microsoft.EntityFrameworkCore;

public sealed record GetInventoryLedgersQuery(
    InventoryLedgerFilterRequest Request,
    Guid CurrentUserId,
    bool IsAdmin) : IRequest<Result<InventoryLedgerPagedResponse>>;

public sealed class GetInventoryLedgersQueryHandler(IFulfillmentDbContext dbContext)
    : IRequestHandler<GetInventoryLedgersQuery, Result<InventoryLedgerPagedResponse>>
{
    public async Task<Result<InventoryLedgerPagedResponse>> Handle(GetInventoryLedgersQuery query, CancellationToken cancellationToken)
    {
        var warehouseResult = await InventoryHelpers.ResolveEffectiveWarehouseIdAsync(
            dbContext, query.Request.WarehouseId, query.CurrentUserId, query.IsAdmin, cancellationToken);
        if (warehouseResult.IsFailure)
            return warehouseResult.Error;

        var effectiveWarehouseId = warehouseResult.Value;
        var warehouse = await dbContext.Warehouses
            .AsNoTracking()
            .FirstOrDefaultAsync(w => w.Id == effectiveWarehouseId, cancellationToken);

        var warehouseName = warehouse?.Name;
        var ledgerQuery = InventoryHelpers.BuildLedgerQuery(dbContext, query.Request, effectiveWarehouseId);

        var summaryData = await ledgerQuery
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

        var pagedData = await ledgerQuery
            .OrderByDescending(l => l.CreatedAt)
            .ToPagedDataAsync(
                query.Request.Page,
                query.Request.PageSize,
                l => new InventoryLedgerResponse(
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
                    l.InventoryItem.Warehouse != null ? l.InventoryItem.Warehouse.Name : warehouseName),
                totalCount: summary.TotalTransactions,
                cancellationToken: cancellationToken);

        return new InventoryLedgerPagedResponse(summary, pagedData);
    }
}

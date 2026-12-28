namespace Fulfillment.Application.Features.Inventories.Queries.ExportInventoryLedgers;

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Interfaces;
using Fulfillment.Application.Interfaces.Excel;
using Fulfillment.Application.Contracts.Inventory;
using MediatR;
using Microsoft.EntityFrameworkCore;

public sealed record ExportInventoryLedgersQuery(
    InventoryLedgerFilterRequest Request,
    Guid CurrentUserId,
    bool IsAdmin) : IRequest<Result<byte[]>>;

public sealed class ExportInventoryLedgersQueryHandler(
    IFulfillmentDbContext dbContext,
    IInventoryExcelExporter? excelExporter = null)
    : IRequestHandler<ExportInventoryLedgersQuery, Result<byte[]>>
{
    public async Task<Result<byte[]>> Handle(ExportInventoryLedgersQuery query, CancellationToken cancellationToken)
    {
        if (excelExporter == null)
            return Error.Unavailable("EXCEL_EXPORTER_NOT_CONFIGURED", "Excel exporter service is not configured.");

        var warehouseResult = await InventoryHelpers.ResolveEffectiveWarehouseIdAsync(
            dbContext,
            query.Request.WarehouseId,
            query.CurrentUserId,
            query.IsAdmin,
            cancellationToken);
        if (warehouseResult.IsFailure)
            return warehouseResult.Error;

        var effectiveWarehouseId = warehouseResult.Value;
        var warehouse = await dbContext.Warehouses
            .AsNoTracking()
            .FirstOrDefaultAsync(w => w.Id == effectiveWarehouseId, cancellationToken);

        var warehouseName = warehouse?.Name;
        var ledgerQuery = InventoryHelpers.BuildLedgerQuery(dbContext, query.Request, effectiveWarehouseId);

        var items = await ledgerQuery
            .OrderByDescending(l => l.CreatedAt)
            .Take(5000)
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

        var inbound = items.Where(x => x.Quantity > 0).Sum(x => x.Quantity);
        var outbound = items.Where(x => x.Quantity < 0).Sum(x => x.Quantity);
        var summary = new InventoryLedgerSummaryResponse(
            TotalInboundQuantity: inbound,
            TotalOutboundQuantity: outbound,
            NetChange: inbound + outbound,
            TotalTransactions: items.Count);

        return excelExporter.ExportLedgersToExcel(items, summary, warehouseName);
    }
}

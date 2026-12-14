namespace Fulfillment.Application.Services.Inventory;

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Interfaces;
using Fulfillment.Application.Interfaces.Excel;
using Microsoft.EntityFrameworkCore;

public sealed class InventoryExportService : IInventoryExportService
{
    private readonly IFulfillmentDbContext _dbContext;
    private readonly IInventoryExcelExporter? _excelExporter;

    public InventoryExportService(
        IFulfillmentDbContext dbContext,
        IInventoryExcelExporter? excelExporter = null)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _excelExporter = excelExporter;
    }

    public async Task<Result<byte[]>> ExportLedgersExcelAsync(
        InventoryLedgerFilterRequest request,
        Guid currentUserId,
        bool isAdmin = false,
        CancellationToken cancellationToken = default)
    {
        if (_excelExporter == null)
        {
            return Error.Unavailable("EXCEL_EXPORTER_NOT_CONFIGURED", "Excel exporter service is not configured.");
        }

        var warehouseResult = await InventoryHelpers.ResolveEffectiveWarehouseIdAsync(_dbContext, request.WarehouseId, currentUserId, isAdmin, cancellationToken);
        if (warehouseResult.IsFailure)
            return warehouseResult.Error;

        var effectiveWarehouseId = warehouseResult.Value;
        var warehouse = await _dbContext.Warehouses
            .AsNoTracking()
            .FirstOrDefaultAsync(w => w.Id == effectiveWarehouseId, cancellationToken);

        var warehouseName = warehouse?.Name;
        var query = InventoryHelpers.BuildLedgerQuery(_dbContext, request, effectiveWarehouseId);

        var items = await query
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

        return _excelExporter.ExportLedgersToExcel(items, summary, warehouseName);
    }
}

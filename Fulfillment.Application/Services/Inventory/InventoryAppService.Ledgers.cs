namespace Fulfillment.Application.Services.Inventory;

using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Fulfillment.Domain.Entities;
using Fulfillment.Domain.Exceptions;

public sealed partial class InventoryAppService
{
    public async Task<InventoryLedgerResponse> RecordLedgerEntryAsync(RecordLedgerRequest request, CancellationToken cancellationToken = default)
    {
        var item = await _dbContext.InventoryItems
            .Include(i => i.Warehouse)
            .FirstOrDefaultAsync(i => i.SkuId == request.SkuId, cancellationToken)
            ?? throw new EntityNotFoundException("INVENTORY_NOT_FOUND", "InventoryItem for SKU", request.SkuId);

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

        return new InventoryLedgerResponse(
            ledger.Id,
            request.SkuId,
            ledger.MovementType,
            ledger.Quantity,
            ledger.ReservationId,
            ledger.ReferenceType,
            ledger.ReferenceId,
            ledger.Note,
            ledger.CreatedAt,
            item.WarehouseId,
            item.Warehouse?.Name);
    }
}

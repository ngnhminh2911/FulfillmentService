namespace Fulfillment.Application.Services.Inventory;

using System;
using System.Threading;
using System.Threading.Tasks;

public interface IInventoryExportService
{
    Task<byte[]> ExportLedgersExcelAsync(
        InventoryLedgerFilterRequest request,
        Guid currentUserId,
        bool isAdmin = false,
        CancellationToken cancellationToken = default);
}

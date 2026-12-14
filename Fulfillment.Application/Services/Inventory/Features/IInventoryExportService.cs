namespace Fulfillment.Application.Services.Inventory;

using System;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;

public interface IInventoryExportService
{
    Task<Result<byte[]>> ExportLedgersExcelAsync(
        InventoryLedgerFilterRequest request,
        Guid currentUserId,
        bool isAdmin = false,
        CancellationToken cancellationToken = default);
}

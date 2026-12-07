namespace Fulfillment.Application.Services.Inventory;

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

public interface IInventoryImportService
{
    Task<InventoryImportPreviewResponse> PreviewImportAsync(
        Stream fileStream,
        string fileName,
        Guid? warehouseId,
        Guid currentUserId,
        bool isAdmin = false,
        CancellationToken cancellationToken = default);
}

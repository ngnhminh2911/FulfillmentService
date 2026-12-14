namespace Fulfillment.Application.Services.Inventory;

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;

public interface IInventoryImportService
{
    Task<Result<InventoryImportPreviewResponse>> PreviewImportAsync(
        Stream fileStream,
        string fileName,
        Guid? warehouseId,
        Guid currentUserId,
        bool isAdmin = false,
        CancellationToken cancellationToken = default);
}

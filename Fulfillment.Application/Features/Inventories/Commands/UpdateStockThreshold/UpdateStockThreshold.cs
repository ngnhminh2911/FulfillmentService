namespace Fulfillment.Application.Features.Inventories.Commands.UpdateStockThreshold;

using System;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Extensions;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Interfaces;
using Fulfillment.Application.Contracts.Inventory;
using MediatR;
using Microsoft.EntityFrameworkCore;

public sealed record UpdateStockThresholdCommand(
    Guid SkuId,
    UpdateStockThresholdRequest Request,
    Guid CurrentUserId,
    bool IsAdmin) : IRequest<Result<InventoryItemResponse>>;

public sealed class UpdateStockThresholdCommandHandler(IFulfillmentDbContext dbContext)
    : IRequestHandler<UpdateStockThresholdCommand, Result<InventoryItemResponse>>
{
    public async Task<Result<InventoryItemResponse>> Handle(UpdateStockThresholdCommand command, CancellationToken cancellationToken)
    {
        var item = await dbContext.InventoryItems
            .Include(i => i.Warehouse)
            .FirstOrDefaultAsync(i => i.SkuId == command.SkuId, cancellationToken);

        if (item is null)
            return Error.NotFound("INVENTORY_NOT_FOUND", $"InventoryItem for SKU with ID '{command.SkuId}' was not found.");

        var accessResult = item.Warehouse.EnsureAccessibleBy(
            command.CurrentUserId,
            command.IsAdmin,
            "You do not have permission to configure stock thresholds for this item.");
        if (accessResult.IsFailure)
            return accessResult.Error;

        item.MinStockThreshold = command.Request.MinStockThreshold;
        if (command.Request.IsLowStockAlertEnabled.HasValue)
            item.IsLowStockAlertEnabled = command.Request.IsLowStockAlertEnabled.Value;
        item.UpdatedAt = DateTimeOffset.UtcNow;

        await dbContext.SaveChangesAsync(cancellationToken);
        return InventoryMapper.ToResponse(item);
    }
}

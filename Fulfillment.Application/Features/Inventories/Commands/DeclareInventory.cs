namespace Fulfillment.Application.Features.Inventories.Commands;

using System;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Extensions;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Interfaces;
using Fulfillment.Application.Contracts.Inventory;
using Fulfillment.Domain.Entities;
using Fulfillment.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

public sealed record DeclareInventoryCommand(
    DeclareInventoryRequest Request,
    Guid CurrentUserId = default,
    bool IsAdmin = true) : IRequest<Result<InventoryItemResponse>>;

public sealed class DeclareInventoryCommandHandler(
    IFulfillmentDbContext dbContext,
    IConcurrencyLockService? lockService = null)
    : IRequestHandler<DeclareInventoryCommand, Result<InventoryItemResponse>>
{
    public async Task<Result<InventoryItemResponse>> Handle(DeclareInventoryCommand command, CancellationToken cancellationToken)
    {
        var request = command.Request;
        using var _ = lockService != null
            ? await lockService.AcquireLockAsync($"inv:sku:{request.SkuId}", cancellationToken: cancellationToken)
            : null;

        var warehouseResult = await dbContext.FindOrFailureAsync<Warehouse>(
            w => w.Id == request.WarehouseId,
            Error.NotFound("WAREHOUSE_NOT_FOUND", $"Warehouse with ID '{request.WarehouseId}' was not found."),
            asNoTracking: false,
            cancellationToken);
        if (warehouseResult.IsFailure)
            return warehouseResult.Error;

        var accessResult = warehouseResult.Value.EnsureAccessibleBy(
            command.CurrentUserId,
            command.IsAdmin,
            "You do not have permission to manage inventory in this warehouse.");
        if (accessResult.IsFailure)
            return accessResult.Error;

        var existing = await dbContext.InventoryItems
            .FirstOrDefaultAsync(i => i.SkuId == request.SkuId && i.WarehouseId == request.WarehouseId, cancellationToken);

        if (existing != null)
            return InventoryMapper.ToResponse(existing);

        var item = InventoryItem.Create(request.SkuId, request.WarehouseId, request.Quantity);
        dbContext.InventoryItems.Add(item);

        if (request.Quantity > 0)
        {
            var ledger = InventoryLedger.Create(
                item.Id,
                InventoryMovementType.Initial.ToString().ToUpperInvariant(),
                request.Quantity,
                note: request.Note ?? "Initial inventory declaration.");
            ledger.InventoryItem = item;
            dbContext.InventoryLedgers.Add(ledger);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return InventoryMapper.ToResponse(item);
    }
}

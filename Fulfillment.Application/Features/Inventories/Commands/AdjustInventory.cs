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
using Fulfillment.Domain.Exceptions;
using MediatR;
using Microsoft.EntityFrameworkCore;

public sealed record AdjustInventoryCommand(
    AdjustInventoryRequest Request,
    Guid CurrentUserId,
    bool IsAdmin) : IRequest<Result<AdjustInventoryResponse>>;

public sealed class AdjustInventoryCommandHandler(
    IFulfillmentDbContext dbContext,
    IConcurrencyLockService? lockService = null)
    : IRequestHandler<AdjustInventoryCommand, Result<AdjustInventoryResponse>>
{
    public async Task<Result<AdjustInventoryResponse>> Handle(AdjustInventoryCommand command, CancellationToken cancellationToken)
    {
        var request = command.Request;
        using var _ = lockService != null
            ? await lockService.AcquireLockAsync($"inv:sku:{request.SkuId}", cancellationToken: cancellationToken)
            : null;

        if (request.Type == InventoryAdjustmentType.Intake && request.Quantity <= 0)
            return Error.Validation("BUSINESS_RULE_VIOLATION", "Quantity for INTAKE must be greater than zero.");

        if (request.Type == InventoryAdjustmentType.Adjust && request.Quantity == 0)
            return Error.Validation("BUSINESS_RULE_VIOLATION", "Quantity for ADJUST cannot be zero.");

        var warehouseResult = await ResolveWarehouseAsync(request.WarehouseId, command.CurrentUserId, command.IsAdmin, cancellationToken);
        if (warehouseResult.IsFailure)
            return warehouseResult.Error;

        var warehouse = warehouseResult.Value;
        var existingItem = warehouse != null
            ? await dbContext.InventoryItems.FirstOrDefaultAsync(i => i.SkuId == request.SkuId && i.WarehouseId == warehouse.Id, cancellationToken)
            : await dbContext.InventoryItems.FirstOrDefaultAsync(i => i.SkuId == request.SkuId, cancellationToken);

        if (existingItem is null)
            return Error.Validation("SKU_NOT_INITIALIZED", $"SKU '{request.SkuId}' has not been declared or approved by CatalogService.");

        try
        {
            existingItem.Adjust(request.Quantity);
        }
        catch (InsufficientInventoryException ex)
        {
            return Error.Validation("INSUFFICIENT_STOCK", ex.Message);
        }
        catch (BusinessRuleValidationException ex)
        {
            return new Error(ex.ErrorCode ?? "BUSINESS_RULE_VIOLATION", ex.Message, ex.StatusCode);
        }

        var movementType = request.Type switch
        {
            InventoryAdjustmentType.Intake => InventoryMovementType.Intake.ToString().ToUpperInvariant(),
            InventoryAdjustmentType.Adjust => InventoryMovementType.Adjust.ToString().ToUpperInvariant(),
            _ => null
        };

        if (movementType is null)
            return Error.Validation("BUSINESS_RULE_VIOLATION", "Unsupported adjustment type.");

        var ledger = InventoryLedger.Create(existingItem.Id, movementType, request.Quantity, note: request.Note);
        ledger.InventoryItem = existingItem;
        dbContext.InventoryLedgers.Add(ledger);

        await dbContext.SaveChangesAsync(cancellationToken);
        return InventoryMapper.ToAdjustResponse(existingItem, ledger.Id);
    }

    private async Task<Result<Warehouse?>> ResolveWarehouseAsync(
        Guid? requestedWarehouseId,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken cancellationToken)
    {
        if (requestedWarehouseId.HasValue && requestedWarehouseId.Value != Guid.Empty)
        {
            var warehouseResult = await dbContext.FindOrFailureAsync<Warehouse>(
                w => w.Id == requestedWarehouseId.Value,
                Error.NotFound("WAREHOUSE_NOT_FOUND", $"Warehouse with ID '{requestedWarehouseId.Value}' was not found."),
                asNoTracking: false,
                cancellationToken);
            if (warehouseResult.IsFailure)
                return warehouseResult.Error;

            var warehouse = warehouseResult.Value;
            var accessResult = warehouse.EnsureAccessibleBy(
                currentUserId,
                isAdmin,
                "You do not have permission to manage inventory in this warehouse.");
            if (accessResult.IsFailure)
                return accessResult.Error;

            return Result.Success<Warehouse?>(warehouse);
        }

        if (!isAdmin && currentUserId != Guid.Empty)
        {
            var sellerWarehouseResult = await dbContext.FindOrFailureAsync<Warehouse>(
                w => w.SellerId == currentUserId && w.IsActive,
                Error.NotFound("WAREHOUSE_NOT_FOUND", "No active warehouse found for your seller account."),
                asNoTracking: false,
                cancellationToken);

            return sellerWarehouseResult.IsFailure
                ? sellerWarehouseResult.Error
                : Result.Success<Warehouse?>(sellerWarehouseResult.Value);
        }

        return Result.Success<Warehouse?>(null);
    }
}

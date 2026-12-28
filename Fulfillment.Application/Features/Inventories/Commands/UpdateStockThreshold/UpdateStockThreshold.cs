namespace Fulfillment.Application.Features.Inventories.Commands.UpdateStockThreshold;

using System;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Services.Inventory;
using MediatR;

public sealed record UpdateStockThresholdCommand(
    Guid SkuId,
    UpdateStockThresholdRequest Request,
    Guid CurrentUserId,
    bool IsAdmin) : IRequest<Result<InventoryItemResponse>>;

public sealed class UpdateStockThresholdCommandHandler(IInventoryStockService stockService)
    : IRequestHandler<UpdateStockThresholdCommand, Result<InventoryItemResponse>>
{
    public Task<Result<InventoryItemResponse>> Handle(UpdateStockThresholdCommand command, CancellationToken cancellationToken)
        => stockService.UpdateThresholdAsync(command.SkuId, command.Request, command.CurrentUserId, command.IsAdmin, cancellationToken);
}

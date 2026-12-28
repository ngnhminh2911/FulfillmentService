namespace Fulfillment.Application.Features.Inventories.Commands.AdjustInventory;

using System;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Services.Inventory;
using MediatR;

public sealed record AdjustInventoryCommand(
    AdjustInventoryRequest Request,
    Guid CurrentUserId,
    bool IsAdmin) : IRequest<Result<AdjustInventoryResponse>>;

public sealed class AdjustInventoryCommandHandler(IInventoryStockService stockService)
    : IRequestHandler<AdjustInventoryCommand, Result<AdjustInventoryResponse>>
{
    public Task<Result<AdjustInventoryResponse>> Handle(AdjustInventoryCommand command, CancellationToken cancellationToken)
        => stockService.AdjustInventoryAsync(command.Request, command.CurrentUserId, command.IsAdmin, cancellationToken);
}

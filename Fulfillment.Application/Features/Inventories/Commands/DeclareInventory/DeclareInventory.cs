namespace Fulfillment.Application.Features.Inventories.Commands.DeclareInventory;

using System;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Services.Inventory;
using MediatR;

public sealed record DeclareInventoryCommand(
    DeclareInventoryRequest Request,
    Guid CurrentUserId = default,
    bool IsAdmin = true) : IRequest<Result<InventoryItemResponse>>;

public sealed class DeclareInventoryCommandHandler(IInventoryStockService stockService)
    : IRequestHandler<DeclareInventoryCommand, Result<InventoryItemResponse>>
{
    public Task<Result<InventoryItemResponse>> Handle(DeclareInventoryCommand command, CancellationToken cancellationToken)
        => command.CurrentUserId == Guid.Empty && command.IsAdmin
            ? stockService.DeclareInventoryAsync(command.Request, cancellationToken)
            : stockService.DeclareInventoryAsync(command.Request, command.CurrentUserId, command.IsAdmin, cancellationToken);
}

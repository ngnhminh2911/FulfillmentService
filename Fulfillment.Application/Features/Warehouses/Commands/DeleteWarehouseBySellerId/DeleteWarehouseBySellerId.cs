namespace Fulfillment.Application.Features.Warehouses.Commands.DeleteWarehouseBySellerId;

using System;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;

public sealed record DeleteWarehouseBySellerIdCommand(Guid SellerId) : IRequest<bool>;

public sealed class DeleteWarehouseBySellerIdCommandHandler(IFulfillmentDbContext dbContext)
    : IRequestHandler<DeleteWarehouseBySellerIdCommand, bool>
{
    public async Task<bool> Handle(DeleteWarehouseBySellerIdCommand command, CancellationToken cancellationToken)
    {
        var warehouse = await dbContext.Warehouses
            .FirstOrDefaultAsync(w => w.SellerId == command.SellerId, cancellationToken);

        if (warehouse is null)
            return false;

        warehouse.IsActive = false;
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }
}

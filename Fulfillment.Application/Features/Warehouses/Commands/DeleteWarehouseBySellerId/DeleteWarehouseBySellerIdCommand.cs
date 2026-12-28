namespace Fulfillment.Application.Features.Warehouses.Commands.DeleteWarehouseBySellerId;

using System;
using MediatR;

public sealed record DeleteWarehouseBySellerIdCommand(Guid SellerId) : IRequest<bool>;

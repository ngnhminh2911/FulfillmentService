namespace Fulfillment.Application.Features.Warehouses.Commands.UpdateWarehouseBySellerId;

using System;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Contracts.Warehouse;
using MediatR;

public sealed record UpdateWarehouseBySellerIdCommand(
    Guid SellerId,
    InternalUpdateSellerWarehouseRequest Request) : IRequest<Result<WarehouseDto>>;

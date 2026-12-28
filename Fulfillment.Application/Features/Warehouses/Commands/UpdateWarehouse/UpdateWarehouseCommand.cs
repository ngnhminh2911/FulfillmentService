namespace Fulfillment.Application.Features.Warehouses.Commands.UpdateWarehouse;

using System;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Contracts.Warehouse;
using MediatR;

public sealed record UpdateWarehouseCommand(
    Guid Id,
    UpdateWarehouseRequest Request,
    Guid CurrentUserId,
    bool IsAdmin) : IRequest<Result<WarehouseDto>>;

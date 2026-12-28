namespace Fulfillment.Application.Features.Warehouses.Queries.GetMyWarehouse;

using System;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Contracts.Warehouse;
using MediatR;

public sealed record GetMyWarehouseQuery(
    Guid UserId,
    bool ProvisionOnRead,
    string? ShopName = null,
    string? Address = null) : IRequest<Result<WarehouseDto>>;

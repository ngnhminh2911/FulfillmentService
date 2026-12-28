namespace Fulfillment.Application.Features.Warehouses.Commands.InitializeWarehouse;

using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Services.Warehouse;
using MediatR;

public sealed record InitializeWarehouseCommand(InternalCreateWarehouseRequest Request)
    : IRequest<Result<InternalWarehouseResponse>>;

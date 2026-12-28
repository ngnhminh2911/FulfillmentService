namespace Fulfillment.Application.Features.Warehouses.Queries.GetWarehouseBySellerId;

using System;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Services.Warehouse;
using MediatR;

public sealed record GetWarehouseBySellerIdQuery(Guid SellerId) : IRequest<Result<WarehouseDto>>;

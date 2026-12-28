namespace Fulfillment.Application.Features.Warehouses.Queries.SearchWarehouses;

using System;
using Fulfillment.Application.Common.Models;
using Fulfillment.Application.Contracts.Warehouse;
using MediatR;

public sealed record SearchWarehousesQuery(
    int Page = 1,
    int PageSize = 20,
    string? Keyword = null,
    string? ProvinceName = null,
    int? ProvinceId = null,
    int? DistrictId = null,
    bool? IsActive = null,
    Guid? SellerId = null) : IRequest<PagedData<WarehouseDto>>;

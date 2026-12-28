namespace Fulfillment.Application.Features.Warehouses.Queries.SearchWarehouses;

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Extensions;
using Fulfillment.Application.Common.Models;
using Fulfillment.Application.Contracts.Warehouse;
using Fulfillment.Application.Interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;

public sealed record SearchWarehousesQuery(
    int Page = 1,
    int PageSize = 20,
    string? Keyword = null,
    string? ProvinceName = null,
    int? ProvinceId = null,
    int? DistrictId = null,
    bool? IsActive = null,
    Guid? SellerId = null) : IRequest<PagedData<WarehouseDto>>;

public sealed class SearchWarehousesQueryHandler(IFulfillmentDbContext dbContext)
    : IRequestHandler<SearchWarehousesQuery, PagedData<WarehouseDto>>
{
    public Task<PagedData<WarehouseDto>> Handle(SearchWarehousesQuery request, CancellationToken cancellationToken)
    {
        var query = dbContext.Warehouses.AsNoTracking();

        if (request.IsActive.HasValue)
            query = query.Where(w => w.IsActive == request.IsActive.Value);
        if (request.SellerId.HasValue && request.SellerId.Value != Guid.Empty)
            query = query.Where(w => w.SellerId == request.SellerId.Value);
        if (request.ProvinceId.HasValue && request.ProvinceId.Value > 0)
            query = query.Where(w => w.ProvinceId == request.ProvinceId.Value);
        if (request.DistrictId.HasValue && request.DistrictId.Value > 0)
            query = query.Where(w => w.DistrictId == request.DistrictId.Value);

        if (!string.IsNullOrWhiteSpace(request.ProvinceName))
        {
            var pName = request.ProvinceName.Trim().ToLower();
            query = query.Where(w => w.ProvinceName != null && w.ProvinceName.ToLower().Contains(pName));
        }

        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var kw = request.Keyword.Trim().ToLower();
            query = query.Where(w => w.Name.ToLower().Contains(kw) ||
                                     w.Code.ToLower().Contains(kw) ||
                                     (w.Address != null && w.Address.ToLower().Contains(kw)) ||
                                     (w.ContactPhone != null && w.ContactPhone.ToLower().Contains(kw)));
        }

        return query
            .OrderByDescending(w => w.CreatedAt)
            .ToPagedDataAsync(request.Page, request.PageSize, WarehouseMapper.DtoProjection, cancellationToken: cancellationToken);
    }
}

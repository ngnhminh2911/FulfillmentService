namespace Fulfillment.Application.Features.Shipments.Queries.ListShipments;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Models;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Interfaces;
using Fulfillment.Application.Contracts.Shipment;
using Fulfillment.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

public sealed record ListShipmentsQuery(ShipmentFilterRequest Request, Guid CurrentUserId, bool IsAdminOrStaff)
    : IRequest<Result<PagedData<ShipmentDto>>>;

public sealed class ListShipmentsQueryHandler(IFulfillmentDbContext dbContext)
    : IRequestHandler<ListShipmentsQuery, Result<PagedData<ShipmentDto>>>
{
    public async Task<Result<PagedData<ShipmentDto>>> Handle(ListShipmentsQuery requestQuery, CancellationToken cancellationToken)
    {
        var request = requestQuery.Request;
        var currentUserId = requestQuery.CurrentUserId;
        var isAdmin = requestQuery.IsAdminOrStaff;

        var query = dbContext.Shipments
            .AsNoTracking()
            .Include(s => s.Items)
            .Include(s => s.Events)
            .Include(s => s.Warehouse)
            .AsQueryable();

        if (!isAdmin)
        {
            query = query.Where(s =>
                (s.Warehouse != null && s.Warehouse.SellerId == currentUserId) ||
                s.CreatedBy == currentUserId ||
                (s.BuyerId != null && s.BuyerId == currentUserId));
        }

        if (request.WarehouseId.HasValue)
            query = query.Where(s => s.WarehouseId == request.WarehouseId.Value);

        if (request.OrderId.HasValue)
            query = query.Where(s => s.OrderId == request.OrderId.Value);

        if (!string.IsNullOrWhiteSpace(request.TrackingNumber))
        {
            var trackingLower = request.TrackingNumber.Trim().ToLowerInvariant();
            query = query.Where(s =>
                (s.TrackingNumber != null && s.TrackingNumber.ToLower().Contains(trackingLower)) ||
                (s.GhnOrderCode != null && s.GhnOrderCode.ToLower().Contains(trackingLower)));
        }

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var searchLower = request.Search.Trim().ToLowerInvariant();
            var isSearchGuid = Guid.TryParse(request.Search.Trim(), out var searchGuid);
            query = query.Where(s =>
                (s.TrackingNumber != null && s.TrackingNumber.ToLower().Contains(searchLower)) ||
                (s.GhnOrderCode != null && s.GhnOrderCode.ToLower().Contains(searchLower)) ||
                (s.SubOrderNo != null && s.SubOrderNo.ToLower().Contains(searchLower)) ||
                (s.ClientOrderCode != null && s.ClientOrderCode.ToLower().Contains(searchLower)) ||
                s.ReceiverName.ToLower().Contains(searchLower) ||
                s.ReceiverPhone.ToLower().Contains(searchLower) ||
                (isSearchGuid && (s.OrderId == searchGuid || s.Id == searchGuid)));
        }

        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            var tokens = request.Status.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var parsedStatuses = new List<ShipmentStatus>(tokens.Length);
            foreach (var token in tokens)
            {
                if (!int.TryParse(token, out _) &&
                    Enum.TryParse<ShipmentStatus>(token, true, out var parsedStatus) &&
                    Enum.IsDefined(typeof(ShipmentStatus), parsedStatus))
                {
                    parsedStatuses.Add(parsedStatus);
                }
                else
                {
                    return Error.Validation("VAL_INVALID_STATUS", $"Invalid shipment status '{token}'.");
                }
            }

            if (parsedStatuses.Count == 1)
            {
                var singleStatus = parsedStatuses[0];
                query = query.Where(s => s.Status == singleStatus);
            }
            else if (parsedStatuses.Count > 1)
            {
                query = query.Where(s => parsedStatuses.Contains(s.Status));
            }
        }

        if (request.FromDate.HasValue)
            query = query.Where(s => s.CreatedAt >= request.FromDate.Value);

        if (request.ToDate.HasValue)
            query = query.Where(s => s.CreatedAt <= request.ToDate.Value);

        var totalCount = await query.CountAsync(cancellationToken);
        var safePage = Math.Max(1, request.Page);
        var safePageSize = Math.Clamp(request.PageSize, 1, 100);

        var sortBy = request.SortBy?.Trim().ToLowerInvariant();
        var sortOrder = request.SortOrder?.Trim().ToLowerInvariant();
        var isAscending = sortOrder is "asc" or "oldest";

        var orderedQuery = (sortBy, isAscending) switch
        {
            ("updatedat" or "updated_at", true) => query.OrderBy(s => s.UpdatedAt).ThenBy(s => s.Id),
            ("updatedat" or "updated_at", false) => query.OrderByDescending(s => s.UpdatedAt).ThenByDescending(s => s.Id),
            (_, true) => query.OrderBy(s => s.CreatedAt).ThenBy(s => s.Id),
            _ => query.OrderByDescending(s => s.CreatedAt).ThenByDescending(s => s.Id)
        };

        var shipments = await orderedQuery
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .ToListAsync(cancellationToken);

        return new PagedData<ShipmentDto>(
            shipments.Select(ShipmentMapper.ToDto).ToList(),
            PaginationMetadata.Create(safePage, safePageSize, totalCount));
    }
}

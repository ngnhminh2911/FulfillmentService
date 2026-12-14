namespace Fulfillment.Application.Services.Shipment;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Models;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Interfaces;
using Fulfillment.Domain.Enums;
using Microsoft.EntityFrameworkCore;

public sealed class ShipmentQueryService : IShipmentQueryService
{
    private readonly IFulfillmentDbContext _dbContext;

    public ShipmentQueryService(IFulfillmentDbContext dbContext)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    public async Task<Result<ShipmentDto>> GetByTrackingNumberAsync(
        string trackingNumber,
        Guid currentUserId = default,
        bool isAdminOrStaff = false,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(trackingNumber))
            return Error.Validation("VAL_INVALID_INPUT", "Tracking number is required.");

        var trimmed = trackingNumber.Trim();
        var trimmedLower = trimmed.ToLowerInvariant();
        var isGuid = Guid.TryParse(trimmed, out var lookupGuid);

        var shipment = await _dbContext.Shipments
            .AsNoTracking()
            .Include(s => s.Items)
            .Include(s => s.Events)
            .Include(s => s.Warehouse)
            .FirstOrDefaultAsync(s =>
                (s.TrackingNumber != null && s.TrackingNumber.ToLower() == trimmedLower) ||
                (s.GhnOrderCode != null && s.GhnOrderCode.ToLower() == trimmedLower) ||
                (s.SubOrderNo != null && s.SubOrderNo.ToLower() == trimmedLower) ||
                (s.ClientOrderCode != null && s.ClientOrderCode.ToLower() == trimmedLower) ||
                (isGuid && (s.OrderId == lookupGuid || s.Id == lookupGuid)),
                cancellationToken);

        return ToAuthorizedDto(shipment, trackingNumber, currentUserId, isAdminOrStaff);
    }

    public async Task<Result<ShipmentDto>> GetByOrderIdAsync(
        Guid orderId,
        Guid currentUserId = default,
        bool isAdminOrStaff = false,
        CancellationToken cancellationToken = default)
    {
        var shipment = await _dbContext.Shipments
            .AsNoTracking()
            .Include(s => s.Items)
            .Include(s => s.Events)
            .Include(s => s.Warehouse)
            .FirstOrDefaultAsync(s => s.OrderId == orderId, cancellationToken);

        return ToAuthorizedDto(shipment, orderId, currentUserId, isAdminOrStaff);
    }

    public async Task<Result<ShipmentDto>> GetByIdAsync(
        Guid shipmentId,
        Guid currentUserId = default,
        bool isAdminOrStaff = false,
        CancellationToken cancellationToken = default)
    {
        var shipment = await _dbContext.Shipments
            .AsNoTracking()
            .Include(s => s.Items)
            .Include(s => s.Events)
            .Include(s => s.Warehouse)
            .FirstOrDefaultAsync(s => s.Id == shipmentId, cancellationToken);

        return ToAuthorizedDto(shipment, shipmentId, currentUserId, isAdminOrStaff);
    }

    private static Result<ShipmentDto> ToAuthorizedDto(
        Domain.Entities.Shipment? shipment,
        object identifier,
        Guid currentUserId,
        bool isAdminOrStaff)
    {
        if (shipment is null)
            return Error.NotFound("SHIPMENT_NOT_FOUND", $"Shipment '{identifier}' was not found.");

        var access = ShipmentMapper.ValidateAccess(shipment, currentUserId, isAdminOrStaff);
        return access.IsFailure ? access.Error : ShipmentMapper.ToDto(shipment);
    }

    public async Task<Result<PagedData<ShipmentDto>>> ListShipmentsAsync(
        ShipmentFilterRequest request,
        Guid currentUserId,
        bool isAdmin = false,
        CancellationToken cancellationToken = default)
    {

        var query = _dbContext.Shipments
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
        {
            query = query.Where(s => s.WarehouseId == request.WarehouseId.Value);
        }

        if (request.OrderId.HasValue)
        {
            query = query.Where(s => s.OrderId == request.OrderId.Value);
        }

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
            var tokens = request.Status
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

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
        {
            query = query.Where(s => s.CreatedAt >= request.FromDate.Value);
        }

        if (request.ToDate.HasValue)
        {
            query = query.Where(s => s.CreatedAt <= request.ToDate.Value);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        int safePage = Math.Max(1, request.Page);
        int safePageSize = Math.Clamp(request.PageSize, 1, 100);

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

        var dtos = shipments.Select(ShipmentMapper.ToDto).ToList();
        return new PagedData<ShipmentDto>(dtos, PaginationMetadata.Create(safePage, safePageSize, totalCount));
    }
}

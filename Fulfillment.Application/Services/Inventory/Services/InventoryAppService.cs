namespace Fulfillment.Application.Services.Inventory;

using System;
using Fulfillment.Application.Interfaces;
using Fulfillment.Domain.Entities;

public sealed partial class InventoryAppService : IInventoryAppService
{
    private readonly IFulfillmentDbContext _dbContext;
    private readonly IConcurrencyLockService? _lockService;

    public InventoryAppService(
        IFulfillmentDbContext dbContext,
        IConcurrencyLockService? lockService = null)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _lockService = lockService;
    }

    private static InventoryItemResponse MapToResponse(InventoryItem item) =>
        InventoryHelpers.ToResponse(item);
}

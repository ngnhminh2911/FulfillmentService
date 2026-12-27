namespace Fulfillment.Application.Common.Extensions;

using System;
using Fulfillment.Application.Common.Results;
using Fulfillment.Domain.Entities;

public static class WarehouseAccessExtensions
{
    /// <summary>
    /// Ensures the caller is an admin, an internal/system caller (<see cref="Guid.Empty"/>),
    /// or the seller who owns <paramref name="warehouse"/>.
    /// </summary>
    public static Result EnsureAccessibleBy(
        this Warehouse? warehouse,
        Guid currentUserId,
        bool isAdmin,
        string forbiddenMessage)
        => !isAdmin && currentUserId != Guid.Empty && warehouse?.SellerId != currentUserId
            ? Result.Failure(Error.Forbidden("FORBIDDEN", forbiddenMessage))
            : Result.Success();
}

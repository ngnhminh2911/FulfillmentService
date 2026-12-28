namespace Fulfillment.Api.Controllers.Internal;

using System;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Api.Extensions;
using Fulfillment.Application.Features.Warehouses.Commands.DeleteWarehouseBySellerId;
using Fulfillment.Application.Features.Warehouses.Commands.InitializeWarehouse;
using Fulfillment.Application.Features.Warehouses.Commands.UpdateWarehouseBySellerId;
using Fulfillment.Application.Contracts.Warehouse;
using MediatR;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/v1/internal/warehouses")]
public sealed class InternalWarehousesController(IMediator mediator) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> CreateInternal(
        [FromBody] InternalCreateWarehouseRequest request,
        CancellationToken cancellationToken)
        => (await mediator.Send(new InitializeWarehouseCommand(request), cancellationToken)).ToCreatedResult(this);

    [HttpPut("seller/{sellerId:guid}")]
    public async Task<IActionResult> UpdateBySellerId(
        [FromRoute] Guid sellerId,
        [FromBody] InternalUpdateSellerWarehouseRequest request,
        CancellationToken cancellationToken)
        => (await mediator.Send(new UpdateWarehouseBySellerIdCommand(sellerId, request), cancellationToken)).ToActionResult(this);

    [HttpDelete("seller/{sellerId:guid}")]
    public async Task<IActionResult> DeleteBySellerId(
        [FromRoute] Guid sellerId,
        CancellationToken cancellationToken)
    {
        await mediator.Send(new DeleteWarehouseBySellerIdCommand(sellerId), cancellationToken);
        return NoContent();
    }
}

namespace Fulfillment.Api.Controllers.Internal;

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Api.Extensions;
using Fulfillment.Application.Features.Inventories.Commands.DeclareInventory;
using Fulfillment.Application.Features.Inventories.Queries.GetInventoryBySkus;
using Fulfillment.Application.Contracts.Inventory;
using MediatR;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/v1/internal/inventories")]
public sealed class InternalInventoriesController(IMediator mediator) : ControllerBase
{
    [HttpPost("initialize")]
    public async Task<IActionResult> InitializeInventory(
        [FromBody] DeclareInventoryRequest request,
        CancellationToken cancellationToken)
        => (await mediator.Send(new DeclareInventoryCommand(request), cancellationToken)).ToActionResult(this);

    [HttpPost("batch-get")]
    public async Task<IActionResult> GetByListSku(
        [FromBody] IReadOnlyList<Guid> skuIds,
        CancellationToken cancellationToken)
        => (await mediator.Send(new GetInventoryBySkusQuery(skuIds), cancellationToken)).ToActionResult(this);
}

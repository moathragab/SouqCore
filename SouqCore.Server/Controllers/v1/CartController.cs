using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SouqCore.Application.Abstractions;
using SouqCore.Application.Features.Carts;
using SouqCore.Server.Security;

namespace SouqCore.Server.Controllers.v1;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/cart")]
[Authorize(Policy = SecurityPolicyNames.CustomerOnly)]
[Produces("application/json")]
public sealed class CartController(IDispatcher dispatcher) : ControllerBase
{
    public sealed record UpdateQuantityRequest(int Quantity);

    [HttpGet]
    [ProducesResponseType<CartDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<CartDto>> GetMyCart(CancellationToken ct)
    {
        var cart = await dispatcher.SendQueryAsync(new GetMyCartQuery(), ct);
        return Ok(cart);
    }

    [HttpPost("items")]
    [ProducesResponseType<CartDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<CartDto>> AddItem(
        [FromBody] AddToCartCommand command,
        CancellationToken ct)
    {
        var cart = await dispatcher.SendCommandAsync(command, ct);
        return Ok(cart);
    }

    [HttpPut("items/{productId:guid}")]
    [ProducesResponseType<CartDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<CartDto>> UpdateQuantity(
        Guid productId,
        [FromBody] UpdateQuantityRequest request,
        CancellationToken ct)
    {
        var cart = await dispatcher.SendCommandAsync(new UpdateCartItemCommand(productId, request.Quantity), ct);
        return Ok(cart);
    }

    [HttpDelete]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ClearCart(CancellationToken ct)
    {
        await dispatcher.SendCommandAsync(new ClearCartCommand(), ct);
        return NoContent();
    }
}

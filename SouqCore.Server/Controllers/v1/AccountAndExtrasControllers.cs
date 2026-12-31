using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SouqCore.Application.Abstractions;
using SouqCore.Application.Features.Account;
using SouqCore.Application.Features.Catalog;
using SouqCore.Server.Security;

namespace SouqCore.Server.Controllers.v1;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/account")]
[Authorize]
[Produces("application/json")]
public sealed class AccountController(IDispatcher dispatcher) : ControllerBase
{
    public sealed record SaveAddressRequest(
        string Label,
        string RecipientName,
        string Phone,
        string City,
        string StreetAddress,
        string? PostalCode,
        bool IsDefault);

    [HttpGet("settings")]
    [ProducesResponseType<AccountSettingsDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AccountSettingsDto>> GetSettings(CancellationToken ct) =>
        Ok(await dispatcher.SendQueryAsync(new GetAccountSettingsQuery(), ct));

    [HttpPut("settings")]
    [ProducesResponseType<AccountSettingsDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AccountSettingsDto>> UpdateSettings(
        [FromBody] UpdateAccountSettingsCommand command,
        CancellationToken ct) =>
        Ok(await dispatcher.SendCommandAsync(command, ct));

    [HttpPost("change-password")]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ChangePassword(
        [FromBody] ChangePasswordCommand command,
        CancellationToken ct)
    {
        await dispatcher.SendCommandAsync(command, ct);
        return NoContent();
    }

    [HttpPost("addresses")]
    [ProducesResponseType<IReadOnlyList<CustomerAddressDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CustomerAddressDto>>> AddAddress(
        [FromBody] SaveAddressRequest request,
        CancellationToken ct) =>
        Ok(await dispatcher.SendCommandAsync(
            new SaveCustomerAddressCommand(null, request.Label, request.RecipientName, request.Phone, request.City, request.StreetAddress, request.PostalCode, request.IsDefault),
            ct));

    [HttpPut("addresses/{addressId:guid}")]
    [ProducesResponseType<IReadOnlyList<CustomerAddressDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CustomerAddressDto>>> UpdateAddress(
        Guid addressId,
        [FromBody] SaveAddressRequest request,
        CancellationToken ct) =>
        Ok(await dispatcher.SendCommandAsync(
            new SaveCustomerAddressCommand(addressId, request.Label, request.RecipientName, request.Phone, request.City, request.StreetAddress, request.PostalCode, request.IsDefault),
            ct));

    [HttpDelete("addresses/{addressId:guid}")]
    [ProducesResponseType<IReadOnlyList<CustomerAddressDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CustomerAddressDto>>> DeleteAddress(
        Guid addressId,
        CancellationToken ct) =>
        Ok(await dispatcher.SendCommandAsync(new DeleteCustomerAddressCommand(addressId), ct));
}

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/notifications")]
[Authorize]
[Produces("application/json")]
public sealed class NotificationsController(IDispatcher dispatcher) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<NotificationsResponseDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<NotificationsResponseDto>> GetMine(CancellationToken ct) =>
        Ok(await dispatcher.SendQueryAsync(new GetMyNotificationsQuery(), ct));

    [HttpPatch("{notificationId:guid}/read")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> MarkRead(Guid notificationId, CancellationToken ct)
    {
        await dispatcher.SendCommandAsync(new MarkNotificationReadCommand(notificationId), ct);
        return NoContent();
    }

    [HttpPost("read-all")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> MarkAllRead(CancellationToken ct)
    {
        await dispatcher.SendCommandAsync(new MarkAllNotificationsReadCommand(), ct);
        return NoContent();
    }
}

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/wishlist")]
[Authorize(Policy = SecurityPolicyNames.CustomerOnly)]
[Produces("application/json")]
public sealed class WishlistController(IDispatcher dispatcher) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<ProductSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ProductSummaryDto>>> GetWishlist(CancellationToken ct) =>
        Ok(await dispatcher.SendQueryAsync(new GetWishlistQuery(), ct));

    [HttpPost("{productId:guid}/toggle")]
    [ProducesResponseType<WishlistToggleResult>(StatusCodes.Status200OK)]
    public async Task<ActionResult<WishlistToggleResult>> Toggle(Guid productId, CancellationToken ct) =>
        Ok(await dispatcher.SendCommandAsync(new ToggleWishlistCommand(productId), ct));
}

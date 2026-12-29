using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SouqCore.Application.Abstractions;
using SouqCore.Application.Common;
using SouqCore.Application.Features.Auth;

namespace SouqCore.Server.Controllers.v1;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/auth")]
[Produces("application/json")]
public sealed class AuthController(IDispatcher dispatcher) : ControllerBase
{
    public const string RefreshCookieName = "souqcore_refresh";

    public sealed record RefreshTokenRequest(string? RefreshToken = null);

    [HttpPost("register/customer")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType<AuthSessionResponse>(StatusCodes.Status201Created)]
    public async Task<ActionResult<AuthSessionResponse>> RegisterCustomer(
        [FromBody] RegisterCustomerCommand command,
        CancellationToken ct)
    {
        var session = await dispatcher.SendCommandAsync(command, ct);
        AppendRefreshCookie(session.Tokens.RefreshToken);
        return CreatedAtAction(nameof(Me), new { version = "1.0" }, session);
    }

    [HttpPost("register/vendor")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType<AuthSessionResponse>(StatusCodes.Status201Created)]
    public async Task<ActionResult<AuthSessionResponse>> RegisterVendor(
        [FromBody] RegisterVendorCommand command,
        CancellationToken ct)
    {
        var session = await dispatcher.SendCommandAsync(command, ct);
        AppendRefreshCookie(session.Tokens.RefreshToken);
        return CreatedAtAction(nameof(Me), new { version = "1.0" }, session);
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType<AuthSessionResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AuthSessionResponse>> Login(
        [FromBody] LoginCommand command,
        CancellationToken ct)
    {
        var session = await dispatcher.SendCommandAsync(command, ct);
        AppendRefreshCookie(session.Tokens.RefreshToken);
        return Ok(session);
    }

    [HttpPost("google")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType<AuthSessionResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AuthSessionResponse>> GoogleLogin(
        [FromBody] GoogleLoginCommand command,
        CancellationToken ct)
    {
        var session = await dispatcher.SendCommandAsync(command, ct);
        AppendRefreshCookie(session.Tokens.RefreshToken);
        return Ok(session);
    }

    [HttpPost("demo-login")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType<AuthSessionResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AuthSessionResponse>> DemoLogin(
        [FromBody] DemoLoginCommand command,
        CancellationToken ct)
    {
        var session = await dispatcher.SendCommandAsync(command, ct);
        AppendRefreshCookie(session.Tokens.RefreshToken);
        return Ok(session);
    }

    [HttpGet("demo-accounts")]
    [AllowAnonymous]
    [ProducesResponseType<IReadOnlyList<DemoAccountDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<DemoAccountDto>>> DemoAccounts(CancellationToken ct)
    {
        var accounts = await dispatcher.SendQueryAsync(new GetDemoAccountsQuery(), ct);
        return Ok(accounts);
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType<AuthSessionResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AuthSessionResponse>> Refresh(
        [FromBody] RefreshTokenRequest? request,
        CancellationToken ct)
    {
        var token = !string.IsNullOrWhiteSpace(request?.RefreshToken)
            ? request.RefreshToken
            : Request.Cookies[RefreshCookieName];

        if (string.IsNullOrWhiteSpace(token))
        {
            throw new UnauthorizedAppException("REFRESH_TOKEN_MISSING", "Refresh token is missing.");
        }

        var session = await dispatcher.SendCommandAsync(new RefreshTokenCommand(token), ct);
        AppendRefreshCookie(session.Tokens.RefreshToken);
        return Ok(session);
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(
        [FromBody] RefreshTokenRequest? request,
        CancellationToken ct)
    {
        var token = !string.IsNullOrWhiteSpace(request?.RefreshToken)
            ? request.RefreshToken
            : Request.Cookies[RefreshCookieName];

        await dispatcher.SendCommandAsync(new LogoutCommand(token), ct);
        Response.Cookies.Delete(RefreshCookieName, new CookieOptions
        {
            HttpOnly = true,
            IsEssential = true,
            SameSite = SameSiteMode.Lax,
            Secure = Request.IsHttps,
            Path = "/api/v1/auth"
        });
        return NoContent();
    }

    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType<AuthUserDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AuthUserDto>> Me(CancellationToken ct)
    {
        var user = await dispatcher.SendQueryAsync(new GetCurrentUserQuery(), ct);
        return Ok(user);
    }

    private void AppendRefreshCookie(string refreshToken)
    {
        Response.Cookies.Append(RefreshCookieName, refreshToken, new CookieOptions
        {
            HttpOnly = true,
            IsEssential = true,
            SameSite = SameSiteMode.Lax,
            Secure = Request.IsHttps,
            Path = "/api/v1/auth",
            Expires = DateTimeOffset.UtcNow.AddDays(14)
        });
    }
}

using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SouqCore.Application.Abstractions;
using SouqCore.Application.Features.Orders;
using SouqCore.Domain.Common;
using SouqCore.Domain.Enums;
using SouqCore.Server.Security;

namespace SouqCore.Server.Controllers.v1;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/orders")]
[Produces("application/json")]
public sealed class OrdersController(
    IDispatcher dispatcher,
    IConfiguration configuration,
    IHostEnvironment hostEnvironment) : ControllerBase
{
    public sealed record CreateCheckoutRequest(
        string ShippingCity,
        string ShippingAddress,
        string? IdempotencyKey = null,
        IReadOnlyList<CheckoutLineRequest>? ExplicitLines = null,
        string? PaymentProvider = null,
        string? ReturnUrl = null,
        string? CouponCode = null);

    [HttpPost("checkout")]
    [Authorize(Policy = SecurityPolicyNames.CustomerOnly)]
    [EnableRateLimiting("checkout")]
    [ProducesResponseType<CheckoutResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<CheckoutResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<CheckoutResponse>> Checkout(
        [FromBody] CreateCheckoutRequest request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKeyHeader,
        CancellationToken ct)
    {
        var resolvedKey = !string.IsNullOrWhiteSpace(idempotencyKeyHeader)
            ? idempotencyKeyHeader.Trim()
            : request.IdempotencyKey?.Trim() ?? string.Empty;

        ValidateReturnUrlIfPresent(request.ReturnUrl);

        var result = await dispatcher.SendCommandAsync(
            new CreateCheckoutCommand(
                request.ShippingCity,
                request.ShippingAddress,
                resolvedKey,
                request.ExplicitLines,
                request.PaymentProvider,
                request.ReturnUrl,
                request.CouponCode),
            ct);

        return result.IsIdempotentReplay
            ? Ok(result)
            : CreatedAtAction(nameof(GetMyOrders), new { version = "1.0" }, result);
    }

    public sealed record SimulatePaymentRequest(bool Succeeded = true);

    [HttpPost("{masterOrderId:guid}/simulate-payment")]
    [Authorize(Policy = SecurityPolicyNames.CustomerOnly)]
    [EnableRateLimiting("checkout")]
    [ProducesResponseType<WebhookProcessResult>(StatusCodes.Status200OK)]
    public async Task<ActionResult<WebhookProcessResult>> SimulatePayment(
        Guid masterOrderId,
        [FromBody] SimulatePaymentRequest? request,
        CancellationToken ct)
    {
        var result = await dispatcher.SendCommandAsync(
            new SimulateOrderPaymentCommand(masterOrderId, request?.Succeeded ?? true),
            ct);
        return Ok(result);
    }

    [HttpPost("paymob/confirm")]
    [AllowAnonymous]
    [EnableRateLimiting("checkout")]
    [ProducesResponseType<WebhookProcessResult>(StatusCodes.Status200OK)]
    public async Task<ActionResult<WebhookProcessResult>> ConfirmPaymobCallback(
        [FromBody] Dictionary<string, string> queryParams,
        CancellationToken ct)
    {
        var result = await dispatcher.SendCommandAsync(new ConfirmPaymobCallbackCommand(queryParams), ct);
        return Ok(result);
    }

    [HttpGet("my")]
    [Authorize(Policy = SecurityPolicyNames.CustomerOnly)]
    [ProducesResponseType<IReadOnlyList<MasterOrderDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<MasterOrderDto>>> GetMyOrders(CancellationToken ct)
    {
        var orders = await dispatcher.SendQueryAsync(new GetMyOrdersQuery(), ct);
        return Ok(orders);
    }

    [HttpPost("{masterOrderId:guid}/cancel")]
    [Authorize(Policy = SecurityPolicyNames.CustomerOnly)]
    [ProducesResponseType<MasterOrderDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<MasterOrderDto>> CancelMyOrder(Guid masterOrderId, CancellationToken ct)
    {
        var order = await dispatcher.SendCommandAsync(new CancelMyOrderCommand(masterOrderId), ct);
        return Ok(order);
    }

    [HttpPost("vendor-orders/{vendorOrderId:guid}/refund")]
    [Authorize(Roles = $"{nameof(UserRole.Customer)},{nameof(UserRole.Admin)}")]
    [EnableRateLimiting("checkout")]
    [ProducesResponseType<MasterOrderDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<MasterOrderDto>> RefundVendorOrder(
        Guid vendorOrderId,
        [FromBody] RefundRequestBody? body = null,
        CancellationToken ct = default)
    {
        var order = await dispatcher.SendCommandAsync(new RequestVendorOrderRefundCommand(vendorOrderId, body?.Reason), ct);
        return Ok(order);
    }

    public sealed record RefundRequestBody(string? Reason = null);

    private void ValidateReturnUrlIfPresent(string? returnUrl)
    {
        if (string.IsNullOrWhiteSpace(returnUrl)) return;
        var trimmed = returnUrl.Trim();
        if (trimmed.StartsWith('/') && !trimmed.StartsWith("//", StringComparison.Ordinal))
        {
            return;
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new DomainRuleViolationException("INVALID_RETURN_URL", "Return URL must be a valid HTTP/HTTPS URL.");
        }

        // Virtual HTTPS callback intercepted directly inside Android/iOS Flutter WebView before navigation.
        if (uri.Scheme == Uri.UriSchemeHttps &&
            uri.Host.Equals("souqcore.local", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var origin = $"{uri.Scheme}://{uri.Authority}";
        var allowedOrigins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
            ?? ["https://localhost:4200", "http://localhost:4200", "http://127.0.0.1:4300", "http://localhost:4300"];

        if (allowedOrigins.Contains(origin, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        if (!hostEnvironment.IsProduction() &&
            (uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
             uri.Host.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase) ||
             uri.Host.Equals("10.0.2.2", StringComparison.OrdinalIgnoreCase) ||
             IsPrivateLanIp(uri.Host)))
        {
            return;
        }

        if (Request.Host.HasValue &&
            string.Equals(uri.Authority, Request.Host.Value, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        throw new DomainRuleViolationException("INVALID_RETURN_URL", "Return URL origin is not permitted.");
    }

    private static bool IsPrivateLanIp(string host)
    {
        if (!System.Net.IPAddress.TryParse(host, out var ip) ||
            ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
        {
            return false;
        }

        var b = ip.GetAddressBytes();
        return b[0] == 10
            || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
            || (b[0] == 192 && b[1] == 168);
    }
}

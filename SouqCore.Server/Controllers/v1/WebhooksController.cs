using System.Text;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SouqCore.Application.Abstractions;
using SouqCore.Application.Common;
using SouqCore.Application.Features.Orders;

namespace SouqCore.Server.Controllers.v1;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/webhooks")]
[Produces("application/json")]
[AllowAnonymous]
public sealed class WebhooksController(
    IDispatcher dispatcher,
    IStripeGateway stripeGateway,
    IHostEnvironment hostEnvironment) : ControllerBase
{
    [HttpPost("stripe")]
    [RequestSizeLimit(1_048_576)]
    [ProducesResponseType<WebhookProcessResult>(StatusCodes.Status200OK)]
    public async Task<ActionResult<WebhookProcessResult>> StripeWebhook(
        [FromHeader(Name = "Stripe-Signature")] string? signatureHeader,
        CancellationToken ct)
    {
        // Prevent forged webhooks with the local dev secret when Stripe is not configured in Production
        if (hostEnvironment.IsProduction() && !stripeGateway.IsLiveMode)
        {
            throw new UnauthorizedAppException(
                "STRIPE_NOT_CONFIGURED",
                "Live Stripe webhook processing is not configured for production.");
        }

        using var reader = new StreamReader(Request.Body, Encoding.UTF8);
        var payloadJson = await reader.ReadToEndAsync(ct);

        var result = await dispatcher.SendCommandAsync(
            new ProcessStripeWebhookCommand(payloadJson, signatureHeader ?? string.Empty),
            ct);

        return Ok(result);
    }

    [HttpPost("paymob")]
    [RequestSizeLimit(1_048_576)]
    [ProducesResponseType<WebhookProcessResult>(StatusCodes.Status200OK)]
    public async Task<ActionResult<WebhookProcessResult>> PaymobWebhook(
        [FromQuery(Name = "hmac")] string? hmacQuery,
        CancellationToken ct)
    {
        using var reader = new StreamReader(Request.Body, Encoding.UTF8);
        var payloadJson = await reader.ReadToEndAsync(ct);

        var result = await dispatcher.SendCommandAsync(
            new ProcessPaymobWebhookCommand(payloadJson, hmacQuery),
            ct);

        return Ok(result);
    }
}

using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SouqCore.Application.Abstractions;

namespace SouqCore.Server.Controllers.v1;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/config")]
[Produces("application/json")]
[AllowAnonymous]
public sealed class ConfigController(
    IConfiguration configuration,
    IDemoAuthOptions demoOptions,
    IPaymobGateway paymobGateway,
    IPlatformSettingRepository platformSettings) : ControllerBase
{
    public sealed record PublicClientConfigResponse(
        string? GoogleClientId,
        bool DemoAuthEnabled,
        bool PaymobEnabled,
        string? PaymobPublicKey,
        string PaymobCurrency,
        decimal UsdToEgpRate,
        bool StripeEnabled,
        string? StripePublishableKey,
        IReadOnlyList<string> EnabledPaymentProviders,
        string? AnnouncementEn = null,
        string? AnnouncementAr = null,
        bool AnnouncementEnabled = false,
        string? SupportEmail = null,
        bool MaintenanceModeEnabled = false,
        bool RegistrationOpen = true,
        bool ReviewsEnabled = true,
        bool PromoCodesEnabled = true,
        string? GoogleAndroidClientId = null);

    [HttpGet("public")]
    [ProducesResponseType<PublicClientConfigResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PublicClientConfigResponse>> GetPublicConfig(CancellationToken ct)
    {
        var stripeSecret = configuration["Stripe:SecretKey"] ?? string.Empty;
        var stripePub = configuration["Stripe:PublishableKey"];
        var stripeEnabled =
            !string.IsNullOrWhiteSpace(stripeSecret) &&
            !stripeSecret.Contains("replace_me", StringComparison.OrdinalIgnoreCase) &&
            (stripeSecret.StartsWith("sk_test_", StringComparison.Ordinal) || stripeSecret.StartsWith("sk_live_", StringComparison.Ordinal));

        var settings = await platformSettings.GetAsync(ct);
        var paymobActive = paymobGateway.IsConfigured && (settings?.PaymobCheckoutEnabled ?? true);
        var cardSandboxActive = settings?.CardSandboxEnabled ?? true;

        var providers = new List<string>();
        if (paymobActive) providers.Add("Paymob");
        if (stripeEnabled) providers.Add("Stripe");
        if (cardSandboxActive) providers.Add("Simulation");

        return Ok(new PublicClientConfigResponse(
            configuration["Google:ClientId"],
            demoOptions.Enabled,
            paymobActive,
            paymobActive ? paymobGateway.PublicKey : null,
            paymobGateway.Currency,
            settings?.UsdToEgpRate ?? paymobGateway.UsdToEgpRate,
            stripeEnabled,
            stripeEnabled ? stripePub : null,
            providers,
            settings?.AnnouncementEn,
            settings?.AnnouncementAr,
            settings?.AnnouncementEnabled ?? false,
            settings?.SupportEmail,
            settings?.MaintenanceModeEnabled ?? false,
            settings?.RegistrationOpen ?? true,
            settings?.ReviewsEnabled ?? true,
            settings?.PromoCodesEnabled ?? true,
            configuration["Google:AndroidClientId"]));
    }
}

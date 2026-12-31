using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CloudinaryDotNet;
using CloudinaryDotNet.Actions;
using Microsoft.Extensions.Configuration;
using SouqCore.Application.Abstractions;
using SouqCore.Application.Common;
using SouqCore.Domain.Enums;
using StackExchange.Redis;
using Stripe;

namespace SouqCore.Infrastructure.Services;

internal sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}

internal sealed class DemoAuthOptions(IConfiguration configuration) : IDemoAuthOptions
{
    public bool Enabled =>
        !string.Equals(configuration["Seed:EnableDemoData"], "false", StringComparison.OrdinalIgnoreCase);
}

internal sealed class NoOpRealtimeNotifier : IRealtimeNotifier
{
    public Task NotifyMasterOrderUpdatedAsync(Guid customerId, Guid masterOrderId, string orderNumber, MasterOrderStatus status, CancellationToken ct) =>
        Task.CompletedTask;

    public Task NotifyVendorOrderUpdatedAsync(Guid customerId, Guid vendorStoreId, Guid vendorOrderId, string subOrderNumber, VendorOrderStatus status, CancellationToken ct) =>
        Task.CompletedTask;

    public Task NotifyLowStockAsync(Guid vendorStoreId, Guid productId, string sku, int availableQuantity, CancellationToken ct) =>
        Task.CompletedTask;

    public Task NotifyUserNotificationAsync(Guid userId, Guid notificationId, string titleEn, string titleAr, CancellationToken ct) =>
        Task.CompletedTask;

    public Task NotifyPublicConfigUpdatedAsync(string source, CancellationToken ct) =>
        Task.CompletedTask;

    public Task NotifyCatalogUpdatedAsync(string scope, Guid? entityId, CancellationToken ct) =>
        Task.CompletedTask;

    public Task NotifyProductReviewsUpdatedAsync(Guid productId, CancellationToken ct) =>
        Task.CompletedTask;

    public Task NotifySystemAnnouncementAsync(string titleEn, string titleAr, string messageEn, string messageAr, string severity, CancellationToken ct) =>
        Task.CompletedTask;
}

/// <summary>
/// Distributed lock backed by Redis atomic SET NX PX + Lua release, with in-memory fallback when Redis is absent.
/// </summary>
internal sealed class RedisDistributedLockService(IConnectionMultiplexer? redis = null) : IDistributedLockService
{
    private const string UnlockLua = """
        if redis.call("get", KEYS[1]) == ARGV[1] then
            return redis.call("del", KEYS[1])
        else
            return 0
        end
        """;

    private static readonly ConcurrentDictionary<string, SemaphoreSlim> LocalLocks = new();

    public async Task<IAsyncDisposable?> TryAcquireAsync(string resourceKey, TimeSpan ttl, CancellationToken ct)
    {
        if (redis is not null && redis.IsConnected)
        {
            var db = redis.GetDatabase();
            var token = Guid.NewGuid().ToString("N");
            var fullKey = $"souqcore:{resourceKey}";

            for (var attempt = 0; attempt < 4; attempt++)
            {
                if (await db.StringSetAsync(fullKey, token, ttl, When.NotExists))
                {
                    return new RedisLockHandle(db, fullKey, token);
                }

                await Task.Delay(50 * (attempt + 1), ct);
            }

            return null;
        }

        var sem = LocalLocks.GetOrAdd(resourceKey, _ => new SemaphoreSlim(1, 1));
        if (!await sem.WaitAsync(TimeSpan.FromSeconds(2), ct))
        {
            return null;
        }

        return new LocalLockHandle(sem);
    }

    private sealed class RedisLockHandle(IDatabase db, string key, string token) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            try
            {
                await db.ScriptEvaluateAsync(UnlockLua, [key], [token]);
            }
            catch
            {
                // TTL guarantees lock expiry even if network drops during release
            }
        }
    }

    private sealed class LocalLockHandle(SemaphoreSlim sem) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            sem.Release();
            return ValueTask.CompletedTask;
        }
    }
}

/// <summary>
/// Stripe Test-Mode gateway with live Stripe.net SDK support and deterministic local simulation fallback.
/// </summary>
internal sealed class StripeGateway(
    IConfiguration configuration,
    IDemoAuthOptions? demoOptions = null,
    IClock? clock = null) : IStripeGateway
{
    private string SecretKey => configuration["Stripe:SecretKey"] ?? string.Empty;
    private string WebhookSecret => configuration["Stripe:WebhookSecret"] ?? "whsec_souqcore_local_dev";

    private bool UseLiveStripe =>
        !string.IsNullOrWhiteSpace(SecretKey) &&
        !SecretKey.Contains("replace_me", StringComparison.OrdinalIgnoreCase) &&
        (SecretKey.StartsWith("sk_test_", StringComparison.Ordinal) || SecretKey.StartsWith("sk_live_", StringComparison.Ordinal));

    public bool IsLiveMode => UseLiveStripe;

    public async Task<PaymentIntentCreationResult> CreatePaymentIntentAsync(
        Guid masterOrderId,
        string orderNumber,
        decimal amount,
        string currency,
        string idempotencyKey,
        CancellationToken ct)
    {
        if (!UseLiveStripe)
        {
            var simId = $"pi_sim_{masterOrderId:N}"[..24];
            var simSecret = $"{simId}_secret_{Guid.NewGuid():N}"[..40];
            return new PaymentIntentCreationResult(simId, simSecret);
        }

        var client = new StripeClient(SecretKey);
        var service = new PaymentIntentService(client);
        var minorAmount = (long)decimal.Round(amount * 100m, 0, MidpointRounding.AwayFromZero);

        var options = new PaymentIntentCreateOptions
        {
            Amount = minorAmount,
            Currency = currency.ToLowerInvariant(),
            AutomaticPaymentMethods = new PaymentIntentAutomaticPaymentMethodsOptions { Enabled = true },
            Metadata = new Dictionary<string, string>
            {
                ["masterOrderId"] = masterOrderId.ToString(),
                ["orderNumber"] = orderNumber
            }
        };

        var intent = await service.CreateAsync(
            options,
            new RequestOptions { IdempotencyKey = idempotencyKey },
            ct);

        return new PaymentIntentCreationResult(intent.Id, intent.ClientSecret);
    }

    public VerifiedStripeWebhook VerifyAndParseWebhook(string payloadJson, string signatureHeader)
    {
        if (string.IsNullOrWhiteSpace(payloadJson) || string.IsNullOrWhiteSpace(signatureHeader))
        {
            throw new UnauthorizedAppException("STRIPE_SIGNATURE_MISSING", "Stripe webhook payload or signature header is missing.");
        }

        if (UseLiveStripe)
        {
            try
            {
                var stripeEvent = EventUtility.ConstructEvent(payloadJson, signatureHeader, WebhookSecret);
                var paymentIntentId = stripeEvent.Data.Object switch
                {
                    PaymentIntent pi => pi.Id,
                    Charge ch => ch.PaymentIntentId ?? string.Empty,
                    _ => string.Empty
                };

                return new VerifiedStripeWebhook(stripeEvent.Id, stripeEvent.Type, paymentIntentId, payloadJson);
            }
            catch (StripeException ex)
            {
                throw new UnauthorizedAppException("STRIPE_SIGNATURE_INVALID", $"Invalid Stripe signature: {ex.Message}");
            }
        }

        // Local simulation mode: reject if demo simulation is disabled in Production
        if (demoOptions is not null && !demoOptions.Enabled &&
            string.Equals(configuration["ASPNETCORE_ENVIRONMENT"], "Production", StringComparison.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAppException("STRIPE_NOT_CONFIGURED", "Live Stripe webhook secret is not configured for production.");
        }

        // Local simulation mode: verify HMAC-SHA256 signature (t=...,v1=...) with replay window
        VerifyLocalSignature(payloadJson, signatureHeader);

        using var doc = JsonDocument.Parse(payloadJson);
        var root = doc.RootElement;
        var eventId = root.GetProperty("id").GetString()
            ?? throw new UnauthorizedAppException("STRIPE_EVENT_INVALID", "Webhook event id missing.");
        var eventType = root.GetProperty("type").GetString()
            ?? throw new UnauthorizedAppException("STRIPE_EVENT_INVALID", "Webhook event type missing.");

        string piId = string.Empty;
        if (root.TryGetProperty("paymentIntentId", out var directPi))
        {
            piId = directPi.GetString() ?? string.Empty;
        }
        else if (root.TryGetProperty("data", out var data) &&
                 data.TryGetProperty("object", out var obj) &&
                 obj.TryGetProperty("id", out var objId))
        {
            piId = objId.GetString() ?? string.Empty;
        }

        return new VerifiedStripeWebhook(eventId, eventType, piId, payloadJson);
    }

    public async Task<string> RefundPaymentAsync(
        string paymentIntentId,
        decimal amount,
        string currency,
        string idempotencyKey,
        CancellationToken ct)
    {
        if (!UseLiveStripe || paymentIntentId.StartsWith("pi_sim_", StringComparison.Ordinal))
        {
            return $"re_sim_{Guid.NewGuid():N}"[..24];
        }

        var client = new StripeClient(SecretKey);
        var service = new RefundService(client);
        var minorAmount = (long)decimal.Round(amount * 100m, 0, MidpointRounding.AwayFromZero);

        var refund = await service.CreateAsync(
            new RefundCreateOptions
            {
                PaymentIntent = paymentIntentId,
                Amount = minorAmount
            },
            new RequestOptions { IdempotencyKey = idempotencyKey },
            ct);

        return refund.Id;
    }

    public string? TryCreateSimulatedWebhookSignature(string payloadJson) =>
        UseLiveStripe ? null : ComputeSimulatedSignature(payloadJson);

    public string ComputeSimulatedSignature(string payloadJson, long? unixTimestamp = null)
    {
        var ts = unixTimestamp ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var signedPayload = $"{ts}.{payloadJson}";
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(WebhookSecret));
        var sig = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(signedPayload))).ToLowerInvariant();
        return $"t={ts},v1={sig}";
    }

    private void VerifyLocalSignature(string payloadJson, string signatureHeader)
    {
        string? timestamp = null;
        string? v1 = null;

        foreach (var part in signatureHeader.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var kv = part.Split('=', 2);
            if (kv.Length != 2) continue;
            if (kv[0] == "t") timestamp = kv[1];
            if (kv[0] == "v1") v1 = kv[1];
        }

        if (string.IsNullOrWhiteSpace(timestamp) || string.IsNullOrWhiteSpace(v1) || !long.TryParse(timestamp, out var tsSeconds))
        {
            throw new UnauthorizedAppException("STRIPE_SIGNATURE_INVALID", "Malformed Stripe-Signature header.");
        }

        var signedPayload = $"{timestamp}.{payloadJson}";
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(WebhookSecret));
        var expectedHex = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(signedPayload))).ToLowerInvariant();

        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(expectedHex),
                Encoding.UTF8.GetBytes(v1.ToLowerInvariant())))
        {
            throw new UnauthorizedAppException("STRIPE_SIGNATURE_INVALID", "Stripe webhook signature verification failed.");
        }

        var nowSeconds = (clock?.UtcNow ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds();
        if (Math.Abs(nowSeconds - tsSeconds) > 300)
        {
            throw new UnauthorizedAppException("STRIPE_SIGNATURE_INVALID", "Stripe webhook timestamp is outside the allowed 5-minute replay window.");
        }
    }
}

internal sealed class CloudinaryMediaStorageService(IConfiguration configuration) : IMediaStorageService
{
    public async Task<string> UploadProductImageAsync(Stream content, string fileName, string contentType, CancellationToken ct)
    {
        const int maxBytes = 5 * 1024 * 1024;
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await content.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > maxBytes)
            {
                throw new Domain.Common.DomainRuleViolationException("IMAGE_SIZE_INVALID", "Product image must be between 1 byte and 5 MB.");
            }
            buffer.Write(chunk, 0, read);
        }

        var bytes = buffer.ToArray();
        if (bytes.Length == 0)
        {
            throw new Domain.Common.DomainRuleViolationException("IMAGE_SIZE_INVALID", "Product image must be between 1 byte and 5 MB.");
        }

        var ext = DetectAllowedImageExtension(bytes)
            ?? throw new Domain.Common.DomainRuleViolationException("IMAGE_FORMAT_INVALID", "Only valid PNG, JPEG, or WEBP images are allowed.");

        var cloudinaryUrl = configuration["Cloudinary:Url"];
        if (!string.IsNullOrWhiteSpace(cloudinaryUrl))
        {
            var cloudinary = new Cloudinary(cloudinaryUrl) { Api = { Secure = true } };
            using var uploadStream = new MemoryStream(bytes);
            var uploadParams = new ImageUploadParams
            {
                File = new FileDescription($"{Guid.NewGuid():N}{ext}", uploadStream),
                Folder = "souqcore/products"
            };
            var result = await cloudinary.UploadAsync(uploadParams);
            if (result.Error is not null)
            {
                throw new InvalidOperationException($"Cloudinary upload failed: {result.Error.Message}");
            }
            return result.SecureUrl.ToString();
        }

        var dir = Path.Combine(AppContext.BaseDirectory, "wwwroot", "uploads", "products");
        Directory.CreateDirectory(dir);
        var safeName = $"{Guid.NewGuid():N}{ext}";
        await System.IO.File.WriteAllBytesAsync(Path.Combine(dir, safeName), bytes, ct);
        return $"/uploads/products/{safeName}";
    }

    private static string? DetectAllowedImageExtension(ReadOnlySpan<byte> bytes)
    {
        // PNG: 89 50 4E 47
        if (bytes.Length >= 4 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47)
            return ".png";
        // JPEG: FF D8 FF
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
            return ".jpg";
        // WEBP: RIFF....WEBP
        if (bytes.Length >= 12 && bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46
            && bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42 && bytes[11] == 0x50)
            return ".webp";
        return null;
    }
}

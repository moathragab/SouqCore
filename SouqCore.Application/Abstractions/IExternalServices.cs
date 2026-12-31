using SouqCore.Domain.Enums;

namespace SouqCore.Application.Abstractions;

public interface IClock
{
    DateTimeOffset UtcNow { get; }
}

public interface IDistributedLockService
{
    /// <summary>
    /// Attempts to acquire an exclusive short-lived distributed lock; returns null if already locked.
    /// </summary>
    Task<IAsyncDisposable?> TryAcquireAsync(string resourceKey, TimeSpan ttl, CancellationToken ct);
}

public sealed record PaymentIntentCreationResult(
    string PaymentIntentId,
    string ClientSecret,
    string? Provider = null,
    string? CheckoutUrl = null);

public sealed record VerifiedStripeWebhook(string EventId, string EventType, string PaymentIntentId, string RawPayloadJson);

public interface IStripeGateway
{
    bool IsLiveMode => false;

    Task<PaymentIntentCreationResult> CreatePaymentIntentAsync(
        Guid masterOrderId,
        string orderNumber,
        decimal amount,
        string currency,
        string idempotencyKey,
        CancellationToken ct);

    VerifiedStripeWebhook VerifyAndParseWebhook(string payloadJson, string signatureHeader);

    string? TryCreateSimulatedWebhookSignature(string payloadJson);

    Task<string> RefundPaymentAsync(
        string paymentIntentId,
        decimal amount,
        string currency,
        string idempotencyKey,
        CancellationToken ct);
}

public sealed record PaymobIntentionCustomer(
    string FullName,
    string Email,
    string City,
    string Address);

public sealed record PaymobIntentionItem(
    string Name,
    decimal UnitPriceUsd,
    int Quantity,
    string Description);

public sealed record PaymobIntentionResult(
    long IntentionOrderId,
    string IntentionId,
    string ClientSecret,
    string CheckoutUrl,
    long AmountCents,
    string Currency);

public sealed record VerifiedPaymobCallback(
    string EventId,
    long PaymobOrderId,
    string? MerchantOrderReference,
    string TransactionId,
    bool Success,
    bool Pending,
    long AmountCents,
    string Currency,
    string RawPayloadJson);

/// <summary>
/// Paymob Egypt Intention v1 &amp; Unified Checkout gateway with strict HMAC-SHA512 verification.
/// </summary>
public interface IPaymobGateway
{
    bool IsConfigured { get; }
    string PublicKey { get; }
    string Currency { get; }
    decimal UsdToEgpRate { get; }

    Task<PaymobIntentionResult> CreateIntentionAsync(
        Guid masterOrderId,
        string orderNumber,
        decimal amountUsd,
        PaymobIntentionCustomer customer,
        IReadOnlyList<PaymobIntentionItem> items,
        string? redirectionUrl,
        CancellationToken ct);

    VerifiedPaymobCallback VerifyAndParseWebhookJson(string payloadJson, string? hmacParam);

    VerifiedPaymobCallback VerifyAndParseQueryCallback(IReadOnlyDictionary<string, string> queryParams);

    Task<string> RefundTransactionAsync(
        string transactionId,
        decimal amountUsd,
        CancellationToken ct);
}

public interface IMediaStorageService
{
    Task<string> UploadProductImageAsync(Stream content, string fileName, string contentType, CancellationToken ct);
}

public interface IRealtimeNotifier
{
    Task NotifyMasterOrderUpdatedAsync(Guid customerId, Guid masterOrderId, string orderNumber, MasterOrderStatus status, CancellationToken ct);
    Task NotifyVendorOrderUpdatedAsync(Guid customerId, Guid vendorStoreId, Guid vendorOrderId, string subOrderNumber, VendorOrderStatus status, CancellationToken ct);
    Task NotifyLowStockAsync(Guid vendorStoreId, Guid productId, string sku, int availableQuantity, CancellationToken ct);
    Task NotifyUserNotificationAsync(Guid userId, Guid notificationId, string titleEn, string titleAr, CancellationToken ct);
    Task NotifyPublicConfigUpdatedAsync(string source, CancellationToken ct);
    Task NotifyCatalogUpdatedAsync(string scope, Guid? entityId, CancellationToken ct);
    Task NotifyProductReviewsUpdatedAsync(Guid productId, CancellationToken ct);
    Task NotifySystemAnnouncementAsync(string titleEn, string titleAr, string messageEn, string messageAr, string severity, CancellationToken ct);
}

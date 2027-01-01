using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using SouqCore.Application;
using SouqCore.Application.Abstractions;
using SouqCore.Domain.Entities;
using SouqCore.Domain.Enums;

namespace SouqCore.Tests.Application;

internal sealed class TestAppHarness : IDisposable
{
    public ServiceProvider Provider { get; }
    public IDispatcher Dispatcher => Provider.GetRequiredService<IDispatcher>();
    public FakeClock Clock { get; } = new();
    public FakeCurrentUser CurrentUser { get; } = new();
    public FakeDemoOptions DemoOptions { get; } = new();
    public FakeStripeGateway Stripe { get; } = new();
    public FakePaymobGateway Paymob { get; } = new();
    public FakeGoogleValidator Google { get; } = new();
    public FakeRealtimeNotifier Realtime { get; } = new();
    public InMemoryStore Store { get; } = new();

    public TestAppHarness()
    {
        var services = new ServiceCollection();
        services.AddSouqCoreApplication();

        services.AddSingleton<IClock>(Clock);
        services.AddSingleton<ICurrentUserService>(CurrentUser);
        services.AddSingleton<IDemoAuthOptions>(DemoOptions);
        services.AddSingleton<IPasswordHasher, FakePasswordHasher>();
        services.AddSingleton<IJwtTokenService, FakeJwtService>();
        services.AddSingleton<IGoogleTokenValidator>(Google);
        services.AddSingleton<IDistributedLockService, FakeDistributedLockService>();
        services.AddSingleton<IStripeGateway>(Stripe);
        services.AddSingleton<IPaymobGateway>(Paymob);
        services.AddSingleton<IRealtimeNotifier>(Realtime);

        services.AddSingleton(Store);
        services.AddSingleton<IUnitOfWork>(Store);
        services.AddSingleton<IUserRepository>(Store);
        services.AddSingleton<IRefreshTokenRepository>(Store);
        services.AddSingleton<IVendorStoreRepository>(Store);
        services.AddSingleton<IProductRepository>(Store);
        services.AddSingleton<IInventoryRepository>(Store);
        services.AddSingleton<ICartRepository>(Store);
        services.AddSingleton<IOrderRepository>(Store);
        services.AddSingleton<ILedgerRepository>(Store);
        services.AddSingleton<IReliabilityRepository>(Store);
        services.AddSingleton<INotificationRepository>(Store);
        services.AddSingleton<ICustomerAddressRepository>(Store);
        services.AddSingleton<IWishlistRepository>(Store);
        services.AddSingleton<IProductReviewRepository>(Store);
        services.AddSingleton<ICouponRepository>(Store);
        services.AddSingleton<IPlatformSettingRepository>(Store);

        Provider = services.BuildServiceProvider();
    }

    public void ActAs(Guid userId, UserRole role, Guid? vendorStoreId = null) =>
        CurrentUser.Set(userId, role, vendorStoreId);

    public void ActAsAnonymous() => CurrentUser.Clear();

    public void Dispose() => Provider.Dispose();
}

internal sealed class FakeClock : IClock
{
    public DateTimeOffset UtcNow { get; set; } = new(2026, 12, 28, 16, 0, 0, TimeSpan.Zero);
}

internal sealed class FakeCurrentUser : ICurrentUserService
{
    public bool IsAuthenticated { get; private set; }
    public Guid? UserId { get; private set; }
    public UserRole? Role { get; private set; }
    public Guid? VendorStoreId { get; private set; }

    public void Set(Guid userId, UserRole role, Guid? vendorStoreId = null)
    {
        IsAuthenticated = true;
        UserId = userId;
        Role = role;
        VendorStoreId = vendorStoreId;
    }

    public void Clear()
    {
        IsAuthenticated = false;
        UserId = null;
        Role = null;
        VendorStoreId = null;
    }
}

internal sealed class FakeDemoOptions : IDemoAuthOptions
{
    public bool Enabled { get; set; } = true;
}

internal sealed class FakePasswordHasher : IPasswordHasher
{
    public string Hash(string password) => $"HASH::{password}";
    public bool Verify(string password, string passwordHash) => passwordHash == $"HASH::{password}";
}

internal sealed class FakeJwtService : IJwtTokenService
{
    private int _counter;

    public AuthTokens CreateTokens(User user, Guid? vendorStoreId)
    {
        var seq = Interlocked.Increment(ref _counter);
        return new($"jwt-{user.Role}-{user.Id:N}-{seq}", $"ref-{user.Id:N}-{seq}", DateTimeOffset.UtcNow.AddHours(1));
    }

    public string HashRefreshToken(string rawRefreshToken) => $"SHA::{rawRefreshToken}";
}

internal sealed class FakeGoogleValidator : IGoogleTokenValidator
{
    public GoogleUserInfo? NextResult { get; set; }

    public Task<GoogleUserInfo?> ValidateIdTokenAsync(string idToken, CancellationToken ct) =>
        Task.FromResult(NextResult);
}

internal sealed class FakeDistributedLockService : IDistributedLockService
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new();

    private sealed class LockHandle(SemaphoreSlim sem) : IAsyncDisposable
    {
        private int _disposed;

        public ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                sem.Release();
            }
            return ValueTask.CompletedTask;
        }
    }

    public async Task<IAsyncDisposable?> TryAcquireAsync(string resourceKey, TimeSpan ttl, CancellationToken ct)
    {
        var sem = _locks.GetOrAdd(resourceKey, _ => new SemaphoreSlim(1, 1));
        if (!await sem.WaitAsync(TimeSpan.FromSeconds(3), ct))
        {
            return null;
        }

        return new LockHandle(sem);
    }
}

internal sealed class FakeStripeGateway : IStripeGateway
{
    public bool IsLiveMode => true;
    public int PaymentIntentCallCount { get; private set; }
    public int RefundCallCount { get; private set; }
    public bool FailNextCreatePaymentIntent { get; set; }

    public Task<PaymentIntentCreationResult> CreatePaymentIntentAsync(
        Guid masterOrderId, string orderNumber, decimal amount, string currency, string idempotencyKey, CancellationToken ct)
    {
        PaymentIntentCallCount++;
        if (FailNextCreatePaymentIntent)
        {
            FailNextCreatePaymentIntent = false;
            throw new InvalidOperationException("Simulated Stripe network failure.");
        }

        return Task.FromResult(new PaymentIntentCreationResult($"pi_test_{orderNumber}", $"secret_{orderNumber}"));
    }

    public VerifiedStripeWebhook VerifyAndParseWebhook(string payloadJson, string signatureHeader)
    {
        using var doc = JsonDocument.Parse(payloadJson);
        var root = doc.RootElement;
        return new VerifiedStripeWebhook(
            root.GetProperty("id").GetString()!,
            root.GetProperty("type").GetString()!,
            root.GetProperty("paymentIntentId").GetString()!,
            payloadJson);
    }

    public string? TryCreateSimulatedWebhookSignature(string payloadJson) => "sim_sig";

    public Task<string> RefundPaymentAsync(
        string paymentIntentId, decimal amount, string currency, string idempotencyKey, CancellationToken ct)
    {
        RefundCallCount++;
        return Task.FromResult($"re_test_{RefundCallCount}");
    }
}

internal sealed class FakePaymobGateway : IPaymobGateway
{
    private long _orderSeq = 700_000;
    public bool IsConfigured { get; set; }
    public string PublicKey => "egy_pk_test_fake";
    public string Currency => "EGP";
    public decimal UsdToEgpRate => 50m;
    public int IntentionCallCount { get; private set; }
    public int RefundCallCount { get; private set; }

    public Task<PaymobIntentionResult> CreateIntentionAsync(
        Guid masterOrderId,
        string orderNumber,
        decimal amountUsd,
        PaymobIntentionCustomer customer,
        IReadOnlyList<PaymobIntentionItem> items,
        string? redirectionUrl,
        CancellationToken ct)
    {
        IntentionCallCount++;
        var orderId = Interlocked.Increment(ref _orderSeq);
        var amountCents = (long)decimal.Round(amountUsd * UsdToEgpRate * 100m, 0, MidpointRounding.AwayFromZero);
        return Task.FromResult(new PaymobIntentionResult(
            orderId,
            $"pi_paymob_test_{orderId}",
            $"egy_csk_test_{orderId}",
            $"https://accept.paymob.com/unifiedcheckout/?publicKey={PublicKey}&clientSecret=egy_csk_test_{orderId}",
            amountCents,
            Currency));
    }

    public VerifiedPaymobCallback VerifyAndParseWebhookJson(string payloadJson, string? hmacParam)
    {
        using var doc = JsonDocument.Parse(payloadJson);
        var root = doc.RootElement;
        return new VerifiedPaymobCallback(
            root.GetProperty("eventId").GetString()!,
            root.GetProperty("paymobOrderId").GetInt64(),
            root.TryGetProperty("merchantOrderReference", out var mRef) ? mRef.GetString() : null,
            root.GetProperty("transactionId").GetString()!,
            root.GetProperty("success").GetBoolean(),
            root.TryGetProperty("pending", out var pend) && pend.GetBoolean(),
            root.GetProperty("amountCents").GetInt64(),
            root.TryGetProperty("currency", out var curr) ? curr.GetString()! : Currency,
            payloadJson);
    }

    public VerifiedPaymobCallback VerifyAndParseQueryCallback(IReadOnlyDictionary<string, string> queryParams) =>
        new(
            queryParams.GetValueOrDefault("id", "q_1"),
            long.Parse(queryParams.GetValueOrDefault("order", "0")),
            queryParams.GetValueOrDefault("merchant_order_id"),
            queryParams.GetValueOrDefault("id", "q_1"),
            string.Equals(queryParams.GetValueOrDefault("success"), "true", StringComparison.OrdinalIgnoreCase),
            string.Equals(queryParams.GetValueOrDefault("pending"), "true", StringComparison.OrdinalIgnoreCase),
            long.Parse(queryParams.GetValueOrDefault("amount_cents", "0")),
            queryParams.GetValueOrDefault("currency", Currency),
            JsonSerializer.Serialize(queryParams));

    public Task<string> RefundTransactionAsync(string transactionId, decimal amountUsd, CancellationToken ct)
    {
        RefundCallCount++;
        return Task.FromResult($"re_paymob_test_{RefundCallCount}");
    }
}

internal sealed class FakeRealtimeNotifier : IRealtimeNotifier
{
    public List<string> Notifications { get; } = [];

    public Task NotifyMasterOrderUpdatedAsync(Guid customerId, Guid masterOrderId, string orderNumber, MasterOrderStatus status, CancellationToken ct)
    {
        Notifications.Add($"Master:{orderNumber}:{status}");
        return Task.CompletedTask;
    }

    public Task NotifyVendorOrderUpdatedAsync(Guid customerId, Guid vendorStoreId, Guid vendorOrderId, string subOrderNumber, VendorOrderStatus status, CancellationToken ct)
    {
        Notifications.Add($"VendorOrder:{subOrderNumber}:{status}");
        return Task.CompletedTask;
    }

    public Task NotifyLowStockAsync(Guid vendorStoreId, Guid productId, string sku, int availableQuantity, CancellationToken ct)
    {
        Notifications.Add($"LowStock:{sku}:{availableQuantity}");
        return Task.CompletedTask;
    }

    public Task NotifyUserNotificationAsync(Guid userId, Guid notificationId, string titleEn, string titleAr, CancellationToken ct)
    {
        Notifications.Add($"UserNotification:{userId}:{titleEn}");
        return Task.CompletedTask;
    }

    public Task NotifyPublicConfigUpdatedAsync(string source, CancellationToken ct)
    {
        Notifications.Add($"PublicConfigUpdated:{source}");
        return Task.CompletedTask;
    }

    public Task NotifyCatalogUpdatedAsync(string scope, Guid? entityId, CancellationToken ct)
    {
        Notifications.Add($"CatalogUpdated:{scope}:{entityId}");
        return Task.CompletedTask;
    }

    public Task NotifyProductReviewsUpdatedAsync(Guid productId, CancellationToken ct)
    {
        Notifications.Add($"ProductReviewsUpdated:{productId}");
        return Task.CompletedTask;
    }

    public Task NotifySystemAnnouncementAsync(string titleEn, string titleAr, string messageEn, string messageAr, string severity, CancellationToken ct)
    {
        Notifications.Add($"SystemAnnouncement:{severity}:{titleEn}");
        return Task.CompletedTask;
    }
}

internal sealed class InMemoryStore :
    IUnitOfWork,
    IUserRepository,
    IRefreshTokenRepository,
    IVendorStoreRepository,
    IProductRepository,
    IInventoryRepository,
    ICartRepository,
    IOrderRepository,
    ILedgerRepository,
    IReliabilityRepository,
    INotificationRepository,
    ICustomerAddressRepository,
    IWishlistRepository,
    IProductReviewRepository,
    ICouponRepository,
    IPlatformSettingRepository
{
    private readonly List<User> _users = [];
    private readonly List<RefreshToken> _refreshTokens = [];
    private readonly List<VendorStore> _stores = [];
    private readonly List<Product> _products = [];
    private readonly List<InventoryItem> _inventories = [];
    private readonly List<InventoryReservation> _reservations = [];
    private readonly List<Cart> _carts = [];
    private readonly List<MasterOrder> _orders = [];
    private readonly List<LedgerEntry> _ledger = [];
    private readonly List<WebhookEvent> _webhooks = [];
    private readonly List<IdempotencyRecord> _idempotency = [];
    private readonly List<OutboxMessage> _outbox = [];
    private readonly List<UserNotification> _notifications = [];
    private readonly List<CustomerAddress> _addresses = [];
    private readonly List<WishlistItem> _wishlist = [];
    private readonly List<ProductReview> _reviews = [];
    private readonly List<Coupon> _coupons = [];
    private readonly object _reliabilityGate = new();
    private PlatformSetting? _platformSetting;

    public Task<int> SaveChangesAsync(CancellationToken ct = default) => Task.FromResult(1);

    public Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken ct = default) =>
        action(ct);

    public Task<User?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        Task.FromResult(_users.FirstOrDefault(u => u.Id == id));

    public Task<User?> GetByEmailAsync(string normalizedEmail, CancellationToken ct = default) =>
        Task.FromResult(_users.FirstOrDefault(u => u.Email == normalizedEmail));

    public Task<bool> ExistsByEmailAsync(string normalizedEmail, CancellationToken ct = default) =>
        Task.FromResult(_users.Any(u => u.Email == normalizedEmail));

    public Task<IReadOnlyList<User>> ListByRoleAsync(UserRole role, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<User>>(_users.Where(u => u.Role == role).ToList());

    Task<IReadOnlyList<User>> IUserRepository.ListAllAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<User>>(_users.ToList());

    public Task AddAsync(User user, CancellationToken ct = default)
    {
        _users.Add(user);
        return Task.CompletedTask;
    }

    public Task<RefreshToken?> GetByTokenHashAsync(string tokenHash, CancellationToken ct = default) =>
        Task.FromResult(_refreshTokens.FirstOrDefault(t => t.TokenHash == tokenHash));

    public Task AddAsync(RefreshToken token, CancellationToken ct = default)
    {
        _refreshTokens.Add(token);
        return Task.CompletedTask;
    }

    public Task RevokeAllForUserAsync(Guid userId, DateTimeOffset utcNow, CancellationToken ct = default)
    {
        foreach (var rt in _refreshTokens.Where(t => t.UserId == userId))
        {
            rt.Revoke(utcNow);
        }

        return Task.CompletedTask;
    }

    Task<VendorStore?> IVendorStoreRepository.GetByIdAsync(Guid id, CancellationToken ct) =>
        Task.FromResult(_stores.FirstOrDefault(s => s.Id == id));

    public Task<VendorStore?> GetByOwnerUserIdAsync(Guid ownerUserId, CancellationToken ct = default) =>
        Task.FromResult(_stores.FirstOrDefault(s => s.OwnerUserId == ownerUserId));

    public Task<bool> ExistsBySlugAsync(string slug, CancellationToken ct = default) =>
        Task.FromResult(_stores.Any(s => s.Slug.Value == slug));

    public Task<IReadOnlyList<VendorStore>> ListAllAsync(VendorStatus? statusFilter = null, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<VendorStore>>(
            _stores.Where(s => !statusFilter.HasValue || s.Status == statusFilter.Value).ToList());

    public Task AddAsync(VendorStore store, CancellationToken ct = default)
    {
        _stores.Add(store);
        return Task.CompletedTask;
    }

    Task<Product?> IProductRepository.GetByIdAsync(Guid id, CancellationToken ct) =>
        Task.FromResult(_products.FirstOrDefault(p => p.Id == id));

    public Task<bool> ExistsBySkuAsync(string sku, CancellationToken ct = default) =>
        Task.FromResult(_products.Any(p => p.Sku.Value == sku));

    public Task<IReadOnlyList<Product>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Product>>(_products.Where(p => ids.Contains(p.Id)).ToList());

    public Task<IReadOnlyList<Product>> ListByVendorAsync(Guid vendorStoreId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Product>>(_products.Where(p => p.VendorStoreId == vendorStoreId).ToList());

    public Task<IReadOnlyList<Product>> ListActiveAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Product>>(_products.Where(p => p.IsActive).ToList());

    Task<IReadOnlyList<Product>> IProductRepository.ListAllAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Product>>(_products.ToList());

    public Task AddAsync(Product product, CancellationToken ct = default)
    {
        _products.Add(product);
        return Task.CompletedTask;
    }

    public Task<InventoryItem?> GetByProductIdAsync(Guid productId, CancellationToken ct = default) =>
        Task.FromResult(_inventories.FirstOrDefault(i => i.ProductId == productId));

    public Task<IReadOnlyList<InventoryItem>> GetByProductIdsAsync(IReadOnlyCollection<Guid> productIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<InventoryItem>>(_inventories.Where(i => productIds.Contains(i.ProductId)).ToList());

    public Task AddItemAsync(InventoryItem item, CancellationToken ct = default)
    {
        _inventories.Add(item);
        return Task.CompletedTask;
    }

    public Task AddReservationAsync(InventoryReservation reservation, CancellationToken ct = default)
    {
        _reservations.Add(reservation);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<InventoryReservation>> ListByMasterOrderAsync(Guid masterOrderId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<InventoryReservation>>(_reservations.Where(r => r.MasterOrderId == masterOrderId).ToList());

    public Task<IReadOnlyList<InventoryReservation>> ListExpiredActiveAsync(DateTimeOffset asOfUtc, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<InventoryReservation>>(_reservations.Where(r => r.IsExpiredAt(asOfUtc)).ToList());

    public Task<Cart?> GetByCustomerIdAsync(Guid customerId, CancellationToken ct = default) =>
        Task.FromResult(_carts.FirstOrDefault(c => c.CustomerId == customerId));

    public Task AddAsync(Cart cart, CancellationToken ct = default)
    {
        _carts.Add(cart);
        return Task.CompletedTask;
    }

    Task<MasterOrder?> IOrderRepository.GetByIdAsync(Guid masterOrderId, CancellationToken ct) =>
        Task.FromResult(_orders.FirstOrDefault(o => o.Id == masterOrderId));

    public Task<MasterOrder?> GetByOrderNumberAsync(string orderNumber, CancellationToken ct = default) =>
        Task.FromResult(_orders.FirstOrDefault(o => o.OrderNumber == orderNumber));

    public Task<MasterOrder?> GetByIdempotencyKeyAsync(string idempotencyKey, CancellationToken ct = default) =>
        Task.FromResult(_orders.FirstOrDefault(o => o.IdempotencyKey == idempotencyKey));

    public Task<MasterOrder?> GetByPaymentIntentIdAsync(string paymentIntentId, CancellationToken ct = default) =>
        Task.FromResult(_orders.FirstOrDefault(o => o.StripePaymentIntentId == paymentIntentId));

    public Task<MasterOrder?> GetByVendorOrderIdAsync(Guid vendorOrderId, CancellationToken ct = default) =>
        Task.FromResult(_orders.FirstOrDefault(o => o.VendorOrders.Any(v => v.Id == vendorOrderId)));

    public Task<IReadOnlyList<MasterOrder>> ListByCustomerAsync(Guid customerId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<MasterOrder>>(_orders.Where(o => o.CustomerId == customerId).ToList());

    public Task<IReadOnlyList<VendorOrder>> ListSubOrdersByVendorAsync(Guid vendorStoreId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<VendorOrder>>(_orders.SelectMany(o => o.VendorOrders).Where(v => v.VendorStoreId == vendorStoreId).ToList());

    public Task<IReadOnlyList<MasterOrder>> ListRecentAsync(int take, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<MasterOrder>>(_orders.OrderByDescending(o => o.CreatedAtUtc).Take(take).ToList());

    public Task AddAsync(MasterOrder order, CancellationToken ct = default)
    {
        _orders.Add(order);
        return Task.CompletedTask;
    }

    public Task AddRangeAsync(IEnumerable<LedgerEntry> entries, CancellationToken ct = default)
    {
        lock (_reliabilityGate)
        {
            _ledger.AddRange(entries);
        }
        return Task.CompletedTask;
    }

    Task<IReadOnlyList<LedgerEntry>> ILedgerRepository.ListByVendorAsync(Guid vendorStoreId, CancellationToken ct)
    {
        lock (_reliabilityGate)
        {
            return Task.FromResult<IReadOnlyList<LedgerEntry>>(_ledger.Where(e => e.VendorStoreId == vendorStoreId).ToList());
        }
    }

    public Task<IReadOnlyList<LedgerEntry>> ListAllAsync(CancellationToken ct = default)
    {
        lock (_reliabilityGate)
        {
            return Task.FromResult<IReadOnlyList<LedgerEntry>>(_ledger.ToList());
        }
    }

    public Task<WebhookEvent?> GetWebhookEventAsync(string provider, string eventId, CancellationToken ct = default)
    {
        lock (_reliabilityGate)
        {
            return Task.FromResult(_webhooks.FirstOrDefault(w => w.Provider == provider && w.EventId == eventId));
        }
    }

    public Task<IReadOnlyList<WebhookEvent>> ListRecentWebhooksAsync(int take, CancellationToken ct = default)
    {
        lock (_reliabilityGate)
        {
            return Task.FromResult<IReadOnlyList<WebhookEvent>>(_webhooks.OrderByDescending(w => w.ProcessedAtUtc).Take(take).ToList());
        }
    }

    public Task AddWebhookEventAsync(WebhookEvent evt, CancellationToken ct = default)
    {
        lock (_reliabilityGate)
        {
            _webhooks.Add(evt);
        }
        return Task.CompletedTask;
    }

    public Task<IdempotencyRecord?> GetIdempotencyRecordAsync(string key, CancellationToken ct = default)
    {
        lock (_reliabilityGate)
        {
            return Task.FromResult(_idempotency.FirstOrDefault(r => r.Key == key));
        }
    }

    public Task AddIdempotencyRecordAsync(IdempotencyRecord record, CancellationToken ct = default)
    {
        lock (_reliabilityGate)
        {
            _idempotency.Add(record);
        }
        return Task.CompletedTask;
    }

    public Task AddOutboxMessageAsync(OutboxMessage message, CancellationToken ct = default)
    {
        lock (_reliabilityGate)
        {
            _outbox.Add(message);
        }
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<OutboxMessage>> ListRecentOutboxAsync(int take, CancellationToken ct = default)
    {
        lock (_reliabilityGate)
        {
            return Task.FromResult<IReadOnlyList<OutboxMessage>>(_outbox.OrderByDescending(m => m.OccurredAtUtc).Take(take).ToList());
        }
    }

    public Task<IReadOnlyList<OutboxMessage>> ListPendingOutboxAsync(int take, CancellationToken ct = default)
    {
        lock (_reliabilityGate)
        {
            return Task.FromResult<IReadOnlyList<OutboxMessage>>(_outbox.Where(m => m.ProcessedAtUtc is null).Take(take).ToList());
        }
    }

    Task<IReadOnlyList<UserNotification>> INotificationRepository.ListByUserAsync(Guid userId, int take, CancellationToken ct)
    {
        lock (_reliabilityGate)
        {
            return Task.FromResult<IReadOnlyList<UserNotification>>(
                _notifications.Where(n => n.UserId == userId).OrderByDescending(n => n.CreatedAtUtc).Take(take).ToList());
        }
    }

    Task<UserNotification?> INotificationRepository.GetByIdAsync(Guid id, CancellationToken ct)
    {
        lock (_reliabilityGate)
        {
            return Task.FromResult(_notifications.FirstOrDefault(n => n.Id == id));
        }
    }

    public Task AddAsync(UserNotification notification, CancellationToken ct = default)
    {
        lock (_reliabilityGate)
        {
            _notifications.Add(notification);
        }
        return Task.CompletedTask;
    }

    public Task MarkAllReadAsync(Guid userId, DateTimeOffset readAtUtc, CancellationToken ct = default)
    {
        foreach (var n in _notifications.Where(n => n.UserId == userId && !n.IsRead))
        {
            n.MarkRead(readAtUtc);
        }
        return Task.CompletedTask;
    }

    Task<IReadOnlyList<CustomerAddress>> ICustomerAddressRepository.ListByUserAsync(Guid userId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<CustomerAddress>>(_addresses.Where(a => a.UserId == userId).ToList());

    Task<CustomerAddress?> ICustomerAddressRepository.GetByIdAsync(Guid id, CancellationToken ct) =>
        Task.FromResult(_addresses.FirstOrDefault(a => a.Id == id));

    public Task AddAsync(CustomerAddress address, CancellationToken ct = default)
    {
        _addresses.Add(address);
        return Task.CompletedTask;
    }

    public Task DeleteAsync(CustomerAddress address, CancellationToken ct = default)
    {
        _addresses.Remove(address);
        return Task.CompletedTask;
    }

    Task<IReadOnlyList<WishlistItem>> IWishlistRepository.ListByUserAsync(Guid userId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<WishlistItem>>(_wishlist.Where(w => w.UserId == userId).ToList());

    public Task<WishlistItem?> GetAsync(Guid userId, Guid productId, CancellationToken ct = default) =>
        Task.FromResult(_wishlist.FirstOrDefault(w => w.UserId == userId && w.ProductId == productId));

    public Task AddAsync(WishlistItem item, CancellationToken ct = default)
    {
        _wishlist.Add(item);
        return Task.CompletedTask;
    }

    public Task DeleteAsync(WishlistItem item, CancellationToken ct = default)
    {
        _wishlist.Remove(item);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<ProductReview>> ListByProductAsync(Guid productId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<ProductReview>>(
            _reviews.Where(r => r.ProductId == productId).OrderByDescending(r => r.CreatedAtUtc).ToList());

    public Task<IReadOnlyList<ProductReview>> ListByProductsAsync(IReadOnlyCollection<Guid> productIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<ProductReview>>(_reviews.Where(r => productIds.Contains(r.ProductId)).ToList());

    public Task<ProductReview?> GetByProductAndCustomerAsync(Guid productId, Guid customerId, CancellationToken ct = default) =>
        Task.FromResult(_reviews.FirstOrDefault(r => r.ProductId == productId && r.CustomerId == customerId));

    public Task AddAsync(ProductReview review, CancellationToken ct = default)
    {
        _reviews.Add(review);
        return Task.CompletedTask;
    }

    public Task<Coupon?> GetByCodeAsync(string normalizedCode, CancellationToken ct = default) =>
        Task.FromResult(_coupons.FirstOrDefault(c => c.Code == normalizedCode));

    Task<Coupon?> ICouponRepository.GetByIdAsync(Guid id, CancellationToken ct) =>
        Task.FromResult(_coupons.FirstOrDefault(c => c.Id == id));

    Task<IReadOnlyList<Coupon>> ICouponRepository.ListAllAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Coupon>>(_coupons.ToList());

    public Task AddAsync(Coupon coupon, CancellationToken ct = default)
    {
        _coupons.Add(coupon);
        return Task.CompletedTask;
    }

    Task<PlatformSetting?> IPlatformSettingRepository.GetAsync(CancellationToken ct) =>
        Task.FromResult(_platformSetting);

    public Task AddAsync(PlatformSetting setting, CancellationToken ct = default)
    {
        _platformSetting = setting;
        return Task.CompletedTask;
    }
}

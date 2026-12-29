using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SouqCore.Application;
using SouqCore.Application.Abstractions;
using SouqCore.Application.Common;
using SouqCore.Application.Features.Auth;
using SouqCore.Application.Features.Catalog;
using SouqCore.Application.Features.Orders;
using SouqCore.Domain.Common;
using SouqCore.Domain.Entities;
using SouqCore.Domain.Enums;
using SouqCore.Domain.ValueObjects;
using SouqCore.Infrastructure;
using SouqCore.Infrastructure.BackgroundJobs;
using SouqCore.Infrastructure.Persistence;
using SouqCore.Infrastructure.Seed;
using SouqCore.Infrastructure.Services;
using StackExchange.Redis;

namespace SouqCore.Tests.Infrastructure;

public sealed class PostgresAndRedisIntegrationTests : IAsyncLifetime
{
    private const string AdminConnStr = "Host=127.0.0.1;Port=5434;Database=postgres;Username=souqcore;Password=souqcore_dev_password_change_me";
    private const string TestDbName = "souqcore_int_test";
    private const string TestPgConnStr = $"Host=127.0.0.1;Port=5434;Database={TestDbName};Username=souqcore;Password=souqcore_dev_password_change_me";
    private const string RedisConnStr = "127.0.0.1:6381";

    private ServiceProvider _services = default!;
    private TestCurrentUserService _currentUser = default!;

    public async Task InitializeAsync()
    {
        NpgsqlConnection.ClearAllPools();

        await using (var adminConn = new NpgsqlConnection(AdminConnStr))
        {
            await adminConn.OpenAsync();
            await using var dropCmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS {TestDbName} WITH (FORCE);", adminConn);
            await dropCmd.ExecuteNonQueryAsync();
            await using var createCmd = new NpgsqlCommand($"CREATE DATABASE {TestDbName};", adminConn);
            await createCmd.ExecuteNonQueryAsync();
        }

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = TestPgConnStr,
                ["ConnectionStrings:Redis"] = RedisConnStr,
                ["Hangfire:Enabled"] = "false",
                ["Seed:EnableDemoData"] = "true",
                ["Jwt:Issuer"] = "SouqCore.Test",
                ["Jwt:Audience"] = "SouqCore.Client",
                ["Jwt:SigningKey"] = "SouqCore-Integration-Test-Signing-Key-2026-32Bytes!",
                ["Stripe:SecretKey"] = "sk_test_replace_me",
                ["Stripe:WebhookSecret"] = "whsec_souqcore_local_dev"
            })
            .Build();

        _currentUser = new TestCurrentUserService();

        var collection = new ServiceCollection();
        collection.AddLogging();
        collection.AddSingleton<IConfiguration>(config);
        collection.AddSingleton<ICurrentUserService>(_currentUser);
        collection.AddSouqCoreApplication();
        collection.AddSouqCoreInfrastructure(config);

        _services = collection.BuildServiceProvider();

        await using var scope = _services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SouqCoreDbContext>();
        await db.Database.MigrateAsync();
        await SeedData.EnsureSeededAsync(_services);
    }

    public async Task DisposeAsync()
    {
        await _services.DisposeAsync();
        NpgsqlConnection.ClearAllPools();

        await using var adminConn = new NpgsqlConnection(AdminConnStr);
        await adminConn.OpenAsync();
        await using var dropCmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS {TestDbName} WITH (FORCE);", adminConn);
        await dropCmd.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task SeedData_And_DapperHealth_Work_Idempotently_Against_Postgres_And_Redis()
    {
        // Calling EnsureSeededAsync again must not duplicate any rows
        await SeedData.EnsureSeededAsync(_services);

        await using var scope = _services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SouqCoreDbContext>();
        var healthReader = scope.ServiceProvider.GetRequiredService<IInfrastructureHealthReader>();

        Assert.Equal(7, await db.Users.CountAsync());
        Assert.Equal(4, await db.VendorStores.CountAsync());
        Assert.Equal(12, await db.Products.CountAsync());
        Assert.Equal(12, await db.InventoryItems.CountAsync());

        var health = await healthReader.CheckHealthAsync();
        Assert.Equal("Healthy", health.Status);
        Assert.Equal("Healthy", health.Database);
        Assert.Equal("Healthy", health.Redis);
        Assert.Equal(3, health.ApprovedVendors);
        Assert.Equal(12, health.ActiveProducts);
    }

    [Fact]
    public async Task Auth_Pbkdf2_Jwt_RefreshRotation_And_ReuseDetection_Persist_In_Postgres()
    {
        await using var scope = _services.CreateAsyncScope();
        var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();
        var db = scope.ServiceProvider.GetRequiredService<SouqCoreDbContext>();

        var session1 = await dispatcher.SendCommandAsync(new LoginCommand("customer@souqcore.dev", "Customer123!"));
        Assert.Equal(UserRole.Customer, session1.User.Role);
        Assert.False(string.IsNullOrWhiteSpace(session1.Tokens.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(session1.Tokens.RefreshToken));

        var session2 = await dispatcher.SendCommandAsync(new RefreshTokenCommand(session1.Tokens.RefreshToken));
        Assert.NotEqual(session1.Tokens.RefreshToken, session2.Tokens.RefreshToken);

        // Replaying the rotated (already revoked) token must fail and revoke all user refresh tokens
        var reuseEx = await Assert.ThrowsAsync<UnauthorizedAppException>(() =>
            dispatcher.SendCommandAsync(new RefreshTokenCommand(session1.Tokens.RefreshToken)));
        Assert.Equal("REFRESH_TOKEN_REUSED", reuseEx.Code);

        db.ChangeTracker.Clear();
        var activeTokens = await db.RefreshTokens
            .Where(t => t.UserId == session1.User.Id && t.RevokedAtUtc == null)
            .CountAsync();
        Assert.Equal(0, activeTokens);
    }

    [Fact]
    public async Task RedisDistributedLock_Enforces_MutualExclusion_And_Releases_Key()
    {
        var lockService = _services.GetRequiredService<IDistributedLockService>();
        var redis = _services.GetRequiredService<IConnectionMultiplexer>();
        var key = $"test:lock:{Guid.NewGuid():N}";

        var handle = await lockService.TryAcquireAsync(key, TimeSpan.FromSeconds(10), CancellationToken.None);
        Assert.NotNull(handle);

        Assert.True(await redis.GetDatabase().KeyExistsAsync($"souqcore:{key}"));

        // Competing acquisition must fail while lock is held
        var contender = await lockService.TryAcquireAsync(key, TimeSpan.FromSeconds(10), CancellationToken.None);
        Assert.Null(contender);

        await handle!.DisposeAsync();
        Assert.False(await redis.GetDatabase().KeyExistsAsync($"souqcore:{key}"));

        // Acquisition succeeds again after disposal
        await using var reacquired = await lockService.TryAcquireAsync(key, TimeSpan.FromSeconds(10), CancellationToken.None);
        Assert.NotNull(reacquired);
    }

    [Fact]
    public async Task MultiVendor_Checkout_StripeWebhook_Outbox_And_ConcurrentLastUnit_Work_In_Postgres_And_Redis()
    {
        await using var setupScope = _services.CreateAsyncScope();
        var db = setupScope.ServiceProvider.GetRequiredService<SouqCoreDbContext>();
        var dispatcher = setupScope.ServiceProvider.GetRequiredService<IDispatcher>();
        var stripe = (StripeGateway)_services.GetRequiredService<IStripeGateway>();

        var customer1 = await db.Users.SingleAsync(u => u.Email == "customer@souqcore.dev");
        var customer2 = await db.Users.SingleAsync(u => u.Email == "sara@souqcore.dev");
        var auraSku = SkuCode.Of("AURA-01");
        var kettleSku = SkuCode.Of("TERROIR-04");
        var aura = await db.Products.SingleAsync(p => p.Sku == auraSku);
        var kettle = await db.Products.SingleAsync(p => p.Sku == kettleSku); // Seeded stock = 2

        // 1. Multi-vendor checkout by customer1 across Nord Audio + Atelier Solis
        _currentUser.Set(customer1.Id, UserRole.Customer);
        var idemKey = $"pg-checkout-{Guid.NewGuid():N}";
        var checkout = await dispatcher.SendCommandAsync(new CreateCheckoutCommand(
            "Cairo",
            "12 Gezira St, Zamalek",
            idemKey,
            [new CheckoutLineRequest(aura.Id, 1), new CheckoutLineRequest(kettle.Id, 1)]));

        Assert.False(checkout.IsIdempotentReplay);
        Assert.Equal(2, checkout.Order.VendorOrders.Count);
        Assert.Equal(335.00m, checkout.Order.TotalAmount); // 240 + 95

        // Replay with exact same idempotency key returns cached result
        var replay = await dispatcher.SendCommandAsync(new CreateCheckoutCommand(
            "Cairo",
            "12 Gezira St, Zamalek",
            idemKey,
            [new CheckoutLineRequest(aura.Id, 1), new CheckoutLineRequest(kettle.Id, 1)]));
        Assert.True(replay.IsIdempotentReplay);
        Assert.Equal(checkout.Order.Id, replay.Order.Id);

        // 2. Stripe HMAC-SHA256 webhook verification (bad sig rejected, valid sig commits ledger + paid status)
        _currentUser.Clear();
        var payload = JsonSerializer.Serialize(new
        {
            id = $"evt_pg_{Guid.NewGuid():N}",
            type = "payment_intent.succeeded",
            paymentIntentId = checkout.Order.StripePaymentIntentId
        });

        var sigEx = await Assert.ThrowsAsync<UnauthorizedAppException>(() =>
            dispatcher.SendCommandAsync(new ProcessStripeWebhookCommand(payload, "t=123,v1=bad_signature")));
        Assert.Equal("STRIPE_SIGNATURE_INVALID", sigEx.Code);

        var validSig = stripe.ComputeSimulatedSignature(payload);
        var wh = await dispatcher.SendCommandAsync(new ProcessStripeWebhookCommand(payload, validSig));
        Assert.False(wh.AlreadyProcessed);

        // Duplicate webhook is ignored idempotently in Postgres
        var whDup = await dispatcher.SendCommandAsync(new ProcessStripeWebhookCommand(payload, validSig));
        Assert.True(whDup.AlreadyProcessed);

        db.ChangeTracker.Clear();
        var persistedOrder = await db.MasterOrders
            .Include(o => o.VendorOrders)
            .SingleAsync(o => o.Id == checkout.Order.Id);
        Assert.Equal(MasterOrderStatus.Paid, persistedOrder.Status);
        Assert.True(await db.LedgerEntries.CountAsync(l => l.MasterOrderId == persistedOrder.Id) >= 2);

        // Outbox processor marks pending outbox messages processed in PostgreSQL
        var outboxJob = setupScope.ServiceProvider.GetRequiredService<OutboxProcessorJob>();
        await outboxJob.ExecuteAsync();
        db.ChangeTracker.Clear();
        Assert.Equal(0, await db.OutboxMessages.CountAsync(m => m.ProcessedAtUtc == null));

        // 3. Concurrent checkout race for the LAST remaining unit of TERROIR-04 (only 1 left!)
        var t1 = Task.Run(async () =>
        {
            await using var s1 = _services.CreateAsyncScope();
            _currentUser.Set(customer1.Id, UserRole.Customer);
            return await s1.ServiceProvider.GetRequiredService<IDispatcher>().SendCommandAsync(
                new CreateCheckoutCommand("Cairo", "Zamalek", $"race-1-{Guid.NewGuid():N}", [new CheckoutLineRequest(kettle.Id, 1)]));
        });

        var t2 = Task.Run(async () =>
        {
            await using var s2 = _services.CreateAsyncScope();
            _currentUser.Set(customer2.Id, UserRole.Customer);
            return await s2.ServiceProvider.GetRequiredService<IDispatcher>().SendCommandAsync(
                new CreateCheckoutCommand("Alexandria", "Stanley", $"race-2-{Guid.NewGuid():N}", [new CheckoutLineRequest(kettle.Id, 1)]));
        });

        var results = await Task.WhenAll(
            t1.ContinueWith(t => (Success: t.IsCompletedSuccessfully, Ex: t.Exception?.InnerException)),
            t2.ContinueWith(t => (Success: t.IsCompletedSuccessfully, Ex: t.Exception?.InnerException)));

        Assert.Equal(1, results.Count(r => r.Success));
        var failure = results.Single(r => !r.Success).Ex;
        Assert.True(
            failure is InsufficientStockException or ConflictAppException,
            $"Expected stock/concurrency failure, got {failure?.GetType().Name}: {failure?.Message}");

        db.ChangeTracker.Clear();
        var kettleInv = await db.InventoryItems.SingleAsync(i => i.ProductId == kettle.Id);
        Assert.Equal(0, kettleInv.AvailableQuantity);
    }

    [Fact]
    public async Task ReservationExpiryJob_Restores_Expired_Hold_Back_To_Available_Stock()
    {
        await using var scope = _services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SouqCoreDbContext>();
        var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();
        var expiryJob = scope.ServiceProvider.GetRequiredService<ReservationExpiryJob>();

        var customer = await db.Users.SingleAsync(u => u.Email == "customer@souqcore.dev");
        var lampSku = SkuCode.Of("SOLIS-03");
        var lamp = await db.Products.SingleAsync(p => p.Sku == lampSku);
        var beforeAvail = (await db.InventoryItems.AsNoTracking().SingleAsync(i => i.ProductId == lamp.Id)).AvailableQuantity;

        _currentUser.Set(customer.Id, UserRole.Customer);
        var checkout = await dispatcher.SendCommandAsync(new CreateCheckoutCommand(
            "Giza",
            "Sheikh Zayed",
            $"expire-test-{Guid.NewGuid():N}",
            [new CheckoutLineRequest(lamp.Id, 2)]));

        db.ChangeTracker.Clear();
        var heldAvail = (await db.InventoryItems.AsNoTracking().SingleAsync(i => i.ProductId == lamp.Id)).AvailableQuantity;
        Assert.Equal(beforeAvail - 2, heldAvail);

        // Age reservation expiration in PostgreSQL past now
        var expiredTime = DateTimeOffset.UtcNow.AddMinutes(-30);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE inventory_reservations SET \"ExpiresAtUtc\" = {expiredTime} WHERE \"MasterOrderId\" = {checkout.Order.Id}");

        await expiryJob.ExecuteAsync();

        db.ChangeTracker.Clear();
        var restoredAvail = (await db.InventoryItems.AsNoTracking().SingleAsync(i => i.ProductId == lamp.Id)).AvailableQuantity;
        var expiredOrder = await db.MasterOrders.AsNoTracking().SingleAsync(o => o.Id == checkout.Order.Id);

        Assert.Equal(beforeAvail, restoredAvail);
        Assert.Equal(MasterOrderStatus.Cancelled, expiredOrder.Status);
    }

    private sealed class TestCurrentUserService : ICurrentUserService
    {
        private readonly AsyncLocal<(bool Auth, Guid? UserId, UserRole? Role, Guid? StoreId)> _state = new();

        public bool IsAuthenticated => _state.Value.Auth;
        public Guid? UserId => _state.Value.UserId;
        public UserRole? Role => _state.Value.Role;
        public Guid? VendorStoreId => _state.Value.StoreId;

        public void Set(Guid userId, UserRole role, Guid? vendorStoreId = null) =>
            _state.Value = (true, userId, role, vendorStoreId);

        public void Clear() => _state.Value = default;
    }
}

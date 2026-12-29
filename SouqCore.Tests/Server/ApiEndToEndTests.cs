using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SouqCore.Application.Abstractions;
using SouqCore.Application.Features.Admin;
using SouqCore.Application.Features.Auth;
using SouqCore.Application.Features.Carts;
using SouqCore.Application.Features.Catalog;
using SouqCore.Application.Features.Orders;
using SouqCore.Application.Features.VendorStudio;
using SouqCore.Domain.Enums;
using SouqCore.Infrastructure.Persistence;
using SouqCore.Infrastructure.Services;
using SouqCore.Server.Controllers.v1;
using SouqCore.Server.Realtime;

namespace SouqCore.Tests.Server;

public sealed class SouqCoreApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string AdminConnStr = "Host=127.0.0.1;Port=5434;Database=postgres;Username=souqcore;Password=souqcore_dev_password_change_me";
    public const string E2eDbName = "souqcore_e2e_test";
    public const string E2ePgConnStr = $"Host=127.0.0.1;Port=5434;Database={E2eDbName};Username=souqcore;Password=souqcore_dev_password_change_me";

    private string? _prevDefaultConn;
    private string? _prevRedisConn;
    private string? _prevHangfireEnabled;

    public async Task InitializeAsync()
    {
        _prevDefaultConn = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        _prevRedisConn = Environment.GetEnvironmentVariable("ConnectionStrings__Redis");
        _prevHangfireEnabled = Environment.GetEnvironmentVariable("Hangfire__Enabled");

        Environment.SetEnvironmentVariable("ConnectionStrings__DefaultConnection", E2ePgConnStr);
        Environment.SetEnvironmentVariable("ConnectionStrings__Redis", "127.0.0.1:6381");
        Environment.SetEnvironmentVariable("Hangfire__Enabled", "false");

        NpgsqlConnection.ClearAllPools();
        await using var adminConn = new NpgsqlConnection(AdminConnStr);
        await adminConn.OpenAsync();
        await using var dropCmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS {E2eDbName} WITH (FORCE);", adminConn);
        await dropCmd.ExecuteNonQueryAsync();
        await using var createCmd = new NpgsqlCommand($"CREATE DATABASE {E2eDbName};", adminConn);
        await createCmd.ExecuteNonQueryAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, cfg) =>
        {
            cfg.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = E2ePgConnStr,
                ["ConnectionStrings:Redis"] = "127.0.0.1:6381",
                ["Hangfire:Enabled"] = "false",
                ["Seed:EnableDemoData"] = "true",
                ["Jwt:Issuer"] = "SouqCore",
                ["Jwt:Audience"] = "SouqCoreClients",
                ["Jwt:SigningKey"] = "SouqCore_E2E_Signing_Key_2026_AtLeast32Chars!",
                ["Stripe:SecretKey"] = "sk_test_replace_me",
                ["Stripe:WebhookSecret"] = "whsec_souqcore_local_dev",
                ["RateLimiting:AuthPermitPerMinute"] = "100",
                ["RateLimiting:CheckoutPermitPerMinute"] = "100"
            });
        });
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        Environment.SetEnvironmentVariable("ConnectionStrings__DefaultConnection", _prevDefaultConn);
        Environment.SetEnvironmentVariable("ConnectionStrings__Redis", _prevRedisConn);
        Environment.SetEnvironmentVariable("Hangfire__Enabled", _prevHangfireEnabled);

        NpgsqlConnection.ClearAllPools();
        await using var adminConn = new NpgsqlConnection(AdminConnStr);
        await adminConn.OpenAsync();
        await using var dropCmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS {E2eDbName} WITH (FORCE);", adminConn);
        await dropCmd.ExecuteNonQueryAsync();
    }
}

[CollectionDefinition("SouqCoreApi")]
public sealed class SouqCoreApiCollection : ICollectionFixture<SouqCoreApiFactory>;

[Collection("SouqCoreApi")]
public sealed class ApiEndToEndTests(SouqCoreApiFactory factory)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public async Task Health_DemoAccounts_And_Public_Catalog_Return_Seeded_Data_Without_Auth()
    {
        using var client = factory.CreateClient();

        var healthResp = await client.GetAsync("/api/health");
        Assert.Equal(HttpStatusCode.OK, healthResp.StatusCode);
        var health = await healthResp.Content.ReadFromJsonAsync<InfrastructureHealthReport>(JsonOptions);
        Assert.NotNull(health);
        Assert.Equal("Healthy", health!.Status);
        Assert.Equal("Healthy", health.Database);
        Assert.Equal("Healthy", health.Redis);
        Assert.True(health.ApprovedVendors >= 3);
        Assert.Equal(12, health.ActiveProducts);

        var vendors = await client.GetFromJsonAsync<IReadOnlyList<VendorSummaryDto>>("/api/v1/catalog/vendors", JsonOptions);
        Assert.NotNull(vendors);
        Assert.Contains(vendors!, v => v.Slug == "nord-audio");
        Assert.Contains(vendors!, v => v.Slug == "kinetik-lab");
        Assert.Contains(vendors!, v => v.Slug == "atelier-solis");
        Assert.DoesNotContain(vendors, v => v.Slug == "cairo-leather"); // Pending store is hidden from public catalog

        var audio = await client.GetFromJsonAsync<PagedResult<ProductSummaryDto>>(
            "/api/v1/catalog/products?category=Audio&inStockOnly=true",
            JsonOptions);
        Assert.NotNull(audio);
        Assert.Equal(3, audio!.TotalCount);

        var detail = await client.GetFromJsonAsync<ProductDetailDto>(
            $"/api/v1/catalog/products/{audio.Items[0].Id}",
            JsonOptions);
        Assert.NotNull(detail);
        Assert.Equal(audio.Items[0].Sku, detail!.Sku);

        var demos = await client.GetFromJsonAsync<IReadOnlyList<DemoAccountDto>>("/api/v1/auth/demo-accounts", JsonOptions);
        Assert.NotNull(demos);
        Assert.Contains(demos!, d => d.Role == UserRole.Customer);
        Assert.Contains(demos!, d => d.Role == UserRole.Vendor);
        Assert.Contains(demos!, d => d.Role == UserRole.Admin);
    }

    [Fact]
    public async Task Auth_Cookies_RefreshRotation_ReuseDetection_And_RoleIsolation_Work_Over_Http()
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            HandleCookies = true,
            AllowAutoRedirect = false
        });

        // Anonymous request to protected endpoint -> 401
        var anonCart = await client.GetAsync("/api/v1/cart");
        Assert.Equal(HttpStatusCode.Unauthorized, anonCart.StatusCode);

        // Register a new customer so refresh reuse revocation doesn't affect other seeded tests
        var email = $"cookie_buyer_{Guid.NewGuid():N}@souqcore.dev";
        var regResp = await client.PostAsJsonAsync(
            "/api/v1/auth/register/customer",
            new RegisterCustomerCommand(email, "Cookie Buyer", "Password123!"),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, regResp.StatusCode);
        Assert.True(regResp.Headers.TryGetValues("Set-Cookie", out var setCookies));
        Assert.Contains(setCookies!, c => c.StartsWith($"{AuthController.RefreshCookieName}=", StringComparison.Ordinal) && c.Contains("httponly", StringComparison.OrdinalIgnoreCase));

        var session1 = (await regResp.Content.ReadFromJsonAsync<AuthSessionResponse>(JsonOptions))!;

        // Verify /api/v1/auth/me works with Bearer JWT
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session1.Tokens.AccessToken);
        var me = await client.GetFromJsonAsync<AuthUserDto>("/api/v1/auth/me", JsonOptions);
        Assert.Equal(email, me!.Email);
        Assert.Equal(UserRole.Customer, me.Role);

        // Strict Role Isolation: Customer cannot access Vendor or Admin portals (403 Forbidden)
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/vendor/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/admin/dashboard")).StatusCode);

        // Cookie-based refresh (empty JSON body -> reads HttpOnly souqcore_refresh cookie!)
        var refreshResp = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { }, JsonOptions);
        Assert.Equal(HttpStatusCode.OK, refreshResp.StatusCode);
        var session2 = (await refreshResp.Content.ReadFromJsonAsync<AuthSessionResponse>(JsonOptions))!;
        Assert.NotEqual(session1.Tokens.RefreshToken, session2.Tokens.RefreshToken);

        // Replay attack using consumed refreshToken in body -> 401 ProblemDetails REFRESH_TOKEN_REUSED
        var replayResp = await client.PostAsJsonAsync(
            "/api/v1/auth/refresh",
            new AuthController.RefreshTokenRequest(session1.Tokens.RefreshToken),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Unauthorized, replayResp.StatusCode);
        var problem = await replayResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        Assert.Equal("REFRESH_TOKEN_REUSED", problem?.Extensions["code"]?.ToString());

        // Logout clears cookie cleanly -> 204 NoContent
        var logoutResp = await client.PostAsJsonAsync("/api/v1/auth/logout", new { }, JsonOptions);
        Assert.Equal(HttpStatusCode.NoContent, logoutResp.StatusCode);
    }

    [Fact]
    public async Task EndToEnd_Checkout_Idempotency_StripeWebhook_MediaUpload_Admin_And_SignalR_Work_Together()
    {
        using var customerClient = factory.CreateClient();
        using var vendorClient = factory.CreateClient();
        using var adminClient = factory.CreateClient();
        using var webhookClient = factory.CreateClient();

        // 1. Authenticate all 3 roles via Demo / Password login
        var customerSession = await LoginAsync(customerClient, "customer@souqcore.dev", "Customer123!");
        var vendorSession = await LoginAsync(vendorClient, "vendor.nord@souqcore.dev", "Vendor123!");
        var adminSession = await LoginAsync(adminClient, "admin@souqcore.dev", "Admin123!");

        Assert.Equal(UserRole.Customer, customerSession.User.Role);
        Assert.Equal(UserRole.Vendor, vendorSession.User.Role);
        Assert.Equal(UserRole.Admin, adminSession.User.Role);

        // Vendor cannot access Customer cart or Admin dashboard
        Assert.Equal(HttpStatusCode.Forbidden, (await vendorClient.GetAsync("/api/v1/cart")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await vendorClient.GetAsync("/api/v1/admin/dashboard")).StatusCode);

        // 2. Connect SignalR Hub clients for Customer & Nord Vendor
        var customerMasterEvents = new ConcurrentQueue<JsonElement>();
        var customerVendorOrderEvents = new ConcurrentQueue<JsonElement>();
        var vendorOrderEvents = new ConcurrentQueue<JsonElement>();
        var vendorLowStockEvents = new ConcurrentQueue<JsonElement>();

        await using var customerHub = CreateHubConnection(customerSession.Tokens.AccessToken);
        customerHub.On<JsonElement>("MasterOrderUpdated", payload => customerMasterEvents.Enqueue(payload));
        customerHub.On<JsonElement>("VendorOrderUpdated", payload => customerVendorOrderEvents.Enqueue(payload));
        await customerHub.StartAsync();

        await using var vendorHub = CreateHubConnection(vendorSession.Tokens.AccessToken);
        vendorHub.On<JsonElement>("VendorOrderUpdated", payload => vendorOrderEvents.Enqueue(payload));
        vendorHub.On<JsonElement>("LowStockAlert", payload => vendorLowStockEvents.Enqueue(payload));
        await vendorHub.StartAsync();

        // 3. Lookup products from catalog: AURA-01 (Nord Audio) + K65-DECK (Kinetik Lab, stock 3, threshold 3)
        var catalog = await customerClient.GetFromJsonAsync<PagedResult<ProductSummaryDto>>(
            "/api/v1/catalog/products?pageSize=20",
            JsonOptions);
        var aura = catalog!.Items.Single(p => p.Sku == "AURA-01");
        var k65 = catalog.Items.Single(p => p.Sku == "K65-DECK");

        // Customer builds multi-vendor cart
        await customerClient.DeleteAsync("/api/v1/cart");
        await customerClient.PostAsJsonAsync("/api/v1/cart/items", new AddToCartCommand(aura.Id, 1), JsonOptions);
        var cartResp = await customerClient.PostAsJsonAsync("/api/v1/cart/items", new AddToCartCommand(k65.Id, 1), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, cartResp.StatusCode);
        var cart = await cartResp.Content.ReadFromJsonAsync<CartDto>(JsonOptions);
        Assert.Equal(2, cart!.VendorGroups.Count);

        // 4. Checkout with Idempotency-Key header
        var idemKey = $"http-e2e-{Guid.NewGuid():N}";
        using var checkoutReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/orders/checkout")
        {
            Content = JsonContent.Create(new OrdersController.CreateCheckoutRequest("Cairo", "14 Tahrir Sq"), options: JsonOptions)
        };
        checkoutReq.Headers.Add("Idempotency-Key", idemKey);
        var checkoutResp = await customerClient.SendAsync(checkoutReq);
        Assert.Equal(HttpStatusCode.Created, checkoutResp.StatusCode);
        var checkout = (await checkoutResp.Content.ReadFromJsonAsync<CheckoutResponse>(JsonOptions))!;
        Assert.False(checkout.IsIdempotentReplay);
        Assert.Equal(2, checkout.Order.VendorOrders.Count);

        // Replay exact same Idempotency-Key -> 200 OK replay
        using var replayReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/orders/checkout")
        {
            Content = JsonContent.Create(new OrdersController.CreateCheckoutRequest("Cairo", "14 Tahrir Sq"), options: JsonOptions)
        };
        replayReq.Headers.Add("Idempotency-Key", idemKey);
        var replayResp = await customerClient.SendAsync(replayReq);
        Assert.Equal(HttpStatusCode.OK, replayResp.StatusCode);
        var replay = (await replayResp.Content.ReadFromJsonAsync<CheckoutResponse>(JsonOptions))!;
        Assert.True(replay.IsIdempotentReplay);
        Assert.Equal(checkout.Order.Id, replay.Order.Id);

        // Mismatched payload with same Idempotency-Key -> 422 ProblemDetails
        using var mismatchReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/orders/checkout")
        {
            Content = JsonContent.Create(new OrdersController.CreateCheckoutRequest("Alexandria", "Corniche Rd"), options: JsonOptions)
        };
        mismatchReq.Headers.Add("Idempotency-Key", idemKey);
        var mismatchResp = await customerClient.SendAsync(mismatchReq);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, mismatchResp.StatusCode);
        var mismatchProblem = await mismatchResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        Assert.Equal("IDEMPOTENCY_PAYLOAD_MISMATCH", mismatchProblem?.Extensions["code"]?.ToString());

        // 5. Stripe webhook: reject bad signature (401), accept valid HMAC signature (200) -> SignalR pushes realtime updates!
        var webhookBody = JsonSerializer.Serialize(new
        {
            id = $"evt_e2e_{Guid.NewGuid():N}",
            type = "payment_intent.succeeded",
            paymentIntentId = checkout.Order.StripePaymentIntentId
        });

        using (var badHook = new HttpRequestMessage(HttpMethod.Post, "/api/v1/webhooks/stripe")
        {
            Content = new StringContent(webhookBody, Encoding.UTF8, "application/json")
        })
        {
            badHook.Headers.Add("Stripe-Signature", "t=100,v1=invalid");
            var badHookResp = await webhookClient.SendAsync(badHook);
            Assert.Equal(HttpStatusCode.Unauthorized, badHookResp.StatusCode);
        }

        var stripeGateway = (StripeGateway)factory.Services.GetRequiredService<IStripeGateway>();
        var validSig = stripeGateway.ComputeSimulatedSignature(webhookBody);

        using (var goodHook = new HttpRequestMessage(HttpMethod.Post, "/api/v1/webhooks/stripe")
        {
            Content = new StringContent(webhookBody, Encoding.UTF8, "application/json")
        })
        {
            goodHook.Headers.Add("Stripe-Signature", validSig);
            var goodHookResp = await webhookClient.SendAsync(goodHook);
            Assert.Equal(HttpStatusCode.OK, goodHookResp.StatusCode);
            var whResult = await goodHookResp.Content.ReadFromJsonAsync<WebhookProcessResult>(JsonOptions);
            Assert.False(whResult!.AlreadyProcessed);
        }

        // Wait briefly for SignalR messages dispatched asynchronously across in-memory TestServer
        await WaitUntilAsync(() => !customerMasterEvents.IsEmpty && !vendorOrderEvents.IsEmpty);
        Assert.Contains(customerMasterEvents, e => e.GetProperty("status").GetString() == "Paid");
        Assert.Contains(vendorOrderEvents, e => e.GetProperty("status").GetString() == "Paid");

        // 6. Nord Vendor Studio: upload valid PNG image (200), reject invalid file (422), advance own order & test isolation
        using (var validForm = new MultipartFormDataContent())
        {
            var pngBytes = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D };
            validForm.Add(new ByteArrayContent(pngBytes), "file", "studio.png");
            var uploadResp = await vendorClient.PostAsync("/api/v1/vendor/media/upload", validForm);
            Assert.Equal(HttpStatusCode.OK, uploadResp.StatusCode);
            var mediaResult = await uploadResp.Content.ReadFromJsonAsync<VendorStudioController.MediaUploadResponse>(JsonOptions);
            Assert.StartsWith("/uploads/products/", mediaResult!.Url, StringComparison.Ordinal);
        }

        using (var badForm = new MultipartFormDataContent())
        {
            badForm.Add(new ByteArrayContent("not-an-image"u8.ToArray()), "file", "evil.txt");
            var badUploadResp = await vendorClient.PostAsync("/api/v1/vendor/media/upload", badForm);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, badUploadResp.StatusCode);
        }

        var nordSubOrder = checkout.Order.VendorOrders.Single(v => v.VendorStoreId == vendorSession.User.VendorStoreId);
        var kinetikSubOrder = checkout.Order.VendorOrders.Single(v => v.VendorStoreId != vendorSession.User.VendorStoreId);

        // Vendor ownership isolation over HTTP: Nord cannot advance Kinetik's sub-order -> 403
        var forbiddenAdvance = await vendorClient.PatchAsJsonAsync(
            $"/api/v1/vendor/orders/{kinetikSubOrder.Id}/status",
            new VendorStudioController.AdvanceVendorOrderStatusRequest(VendorOrderStatus.Processing),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenAdvance.StatusCode);

        // Nord advances own sub-order Processing -> Shipped
        var procResp = await vendorClient.PatchAsJsonAsync(
            $"/api/v1/vendor/orders/{nordSubOrder.Id}/status",
            new VendorStudioController.AdvanceVendorOrderStatusRequest(VendorOrderStatus.Processing),
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, procResp.StatusCode);

        var shipResp = await vendorClient.PatchAsJsonAsync(
            $"/api/v1/vendor/orders/{nordSubOrder.Id}/status",
            new VendorStudioController.AdvanceVendorOrderStatusRequest(VendorOrderStatus.Shipped, "TRK-HTTP-01"),
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, shipResp.StatusCode);
        var shipped = await shipResp.Content.ReadFromJsonAsync<VendorOrderDto>(JsonOptions);
        Assert.Equal(VendorOrderStatus.Shipped, shipped!.Status);
        Assert.Equal("TRK-HTTP-01", shipped.TrackingCode);

        await WaitUntilAsync(() => customerVendorOrderEvents.Any(e => e.GetProperty("status").GetString() == "Shipped"));

        // 7. Customer sees updated order in /api/v1/orders/my; new Vendor registers -> Admin approves via dashboard
        var myOrders = await customerClient.GetFromJsonAsync<IReadOnlyList<MasterOrderDto>>("/api/v1/orders/my", JsonOptions);
        Assert.Contains(myOrders!, o => o.Id == checkout.Order.Id && o.Status == MasterOrderStatus.Paid);

        var slug = $"artisan-{Guid.NewGuid():N}"[..18];
        using var regVendorClient = factory.CreateClient();
        var newVendorReg = await regVendorClient.PostAsJsonAsync(
            "/api/v1/auth/register/vendor",
            new RegisterVendorCommand(
                $"vendor.{slug}@souqcore.dev",
                "Artisan Owner",
                "Vendor123!",
                slug,
                "Artisan Goods",
                "حرف يدوية",
                "Handcrafted goods",
                "منتجات يدوية"),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, newVendorReg.StatusCode);

        var adminDash = await adminClient.GetFromJsonAsync<AdminDashboardDto>("/api/v1/admin/dashboard", JsonOptions);
        Assert.True(adminDash!.GrossMerchandiseVolume >= checkout.Order.TotalAmount);
        var pendingVendor = adminDash.Vendors.Single(v => v.Slug == slug);

        var approveResp = await adminClient.PatchAsJsonAsync(
            $"/api/v1/admin/vendors/{pendingVendor.Id}/review",
            new AdminController.ReviewVendorStatusRequest(Approve: true, CommissionRate: 0.12m),
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, approveResp.StatusCode);
        var approved = await approveResp.Content.ReadFromJsonAsync<AdminVendorDto>(JsonOptions);
        Assert.Equal(VendorStatus.Approved, approved!.Status);
        Assert.Equal(0.12m, approved.CommissionRate);
    }

    [Fact]
    public async Task RateLimiting_Returns_429_ProblemDetails_When_Auth_Threshold_Exceeded()
    {
        using var throttledFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, cfg) =>
            {
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["RateLimiting:AuthPermitPerMinute"] = "2"
                });
            });
        });

        using var client = throttledFactory.CreateClient();

        var first = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginCommand("nobody@souqcore.dev", "WrongPass123!"),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Unauthorized, first.StatusCode);

        var second = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginCommand("nobody@souqcore.dev", "WrongPass123!"),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Unauthorized, second.StatusCode);

        var third = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginCommand("nobody@souqcore.dev", "WrongPass123!"),
            JsonOptions);
        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
        var problem = await third.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        Assert.Equal("RATE_LIMIT_EXCEEDED", problem?.Extensions["code"]?.ToString());
    }

    private static async Task<AuthSessionResponse> LoginAsync(HttpClient client, string email, string password)
    {
        var resp = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginCommand(email, password), JsonOptions);
        resp.EnsureSuccessStatusCode();
        var session = (await resp.Content.ReadFromJsonAsync<AuthSessionResponse>(JsonOptions))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Tokens.AccessToken);
        return session;
    }

    private HubConnection CreateHubConnection(string accessToken)
    {
        var hubUrl = new Uri(factory.Server.BaseAddress, SouqCoreHub.HubPath);
        return new HubConnectionBuilder()
            .WithUrl(hubUrl, options =>
            {
                options.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                options.AccessTokenProvider = () => Task.FromResult<string?>(accessToken);
            })
            .Build();
    }

    private static async Task WaitUntilAsync(Func<bool> predicate, int timeoutMs = 4000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (predicate()) return;
            await Task.Delay(50);
        }
        Assert.True(predicate(), "Timed out waiting for async SignalR condition.");
    }
}

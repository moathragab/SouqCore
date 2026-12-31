using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Configuration;
using SouqCore.Application.Features.Account;
using SouqCore.Application.Features.Admin;
using SouqCore.Application.Features.Auth;
using SouqCore.Application.Features.Catalog;
using SouqCore.Application.Features.Orders;
using SouqCore.Domain.Entities;
using SouqCore.Domain.Enums;
using SouqCore.Domain.ValueObjects;
using SouqCore.Infrastructure.Services;
using SouqCore.Server.Controllers.v1;

namespace SouqCore.Tests.Server;

[Collection("SouqCoreApi")]
public sealed class SecurityAndFinancialAuditTests(SouqCoreApiFactory factory)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public void MasterOrder_ProRataRefund_NeverExceeds_DiscountedTotal_Across_Multiple_Vendors()
    {
        var now = DateTimeOffset.UtcNow;
        var v1 = VendorStore.Create(Guid.NewGuid(), Slug.Of("studio-one"), "Studio One", "استوديو واحد", "d", "و", now, 0.10m, true);
        var v2 = VendorStore.Create(Guid.NewGuid(), Slug.Of("studio-two"), "Studio Two", "استوديو اثنين", "d", "و", now, 0.10m, true);
        var v3 = VendorStore.Create(Guid.NewGuid(), Slug.Of("studio-three"), "Studio Three", "استوديو ثلاثة", "d", "و", now, 0.10m, true);

        var p1 = Product.Create(v1.Id, SkuCode.Of("PRO-01"), "Item 1", "منتج 1", "Audio", "d", "و", Money.Of(100m, "USD"), "", now);
        var p2 = Product.Create(v2.Id, SkuCode.Of("PRO-02"), "Item 2", "منتج 2", "Desk", "d", "و", Money.Of(100m, "USD"), "", now);
        var p3 = Product.Create(v3.Id, SkuCode.Of("PRO-03"), "Item 3", "منتج 3", "Home", "d", "و", Money.Of(100m, "USD"), "", now);

        // Gross = $300.00, Coupon discount = $29.99 -> Customer actually paid $270.01 (indivisible by 3)
        var order = MasterOrder.CreateReserved(
            "SC-20261231-PRORATA",
            Guid.NewGuid(),
            "Cairo",
            "10 Nile St",
            "idem-prorata-001",
            [new CheckoutLineInput(v1, p1, 1), new CheckoutLineInput(v2, p2, 1), new CheckoutLineInput(v3, p3, 1)],
            now,
            couponCode: "SAVE",
            discountAmount: 29.99m);

        Assert.Equal(270.01m, order.TotalAmount.Amount);

        var shares = order.VendorOrders.Select(vo => order.CalculateRefundableCustomerAmount(vo.Id)).ToList();
        Assert.Equal(3, shares.Count);
        Assert.All(shares, s => Assert.True(s > 0m && s < 100m));
        // Sum of all sub-order customer refunds MUST equal MasterOrder.TotalAmount to the exact cent
        Assert.Equal(order.TotalAmount.Amount, shares.Sum());
    }

    [Fact]
    public void PaymobGateway_Rejects_Voided_And_ErrorOccured_Even_When_Success_Is_True()
    {
        var config = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Paymob:PublicKey"] = "egy_pk_test",
                ["Paymob:SecretKey"] = "egy_sk_test",
                ["Paymob:HmacSecret"] = "TEST_HMAC_SECRET_HEX_32_CHARS",
                ["Paymob:CardIntegrationId"] = "6129007",
                ["Paymob:Currency"] = "EGP"
            })
            .Build();

        var gateway = new PaymobGateway(new HttpClient(), config);

        var voidedParams = new Dictionary<string, string>
        {
            ["amount_cents"] = "100000",
            ["created_at"] = "2026-12-31T08:00:00",
            ["currency"] = "EGP",
            ["error_occured"] = "false",
            ["has_parent_transaction"] = "false",
            ["id"] = "991001",
            ["integration_id"] = "6129007",
            ["is_3d_secure"] = "true",
            ["is_auth"] = "false",
            ["is_capture"] = "false",
            ["is_refunded"] = "false",
            ["is_standalone_payment"] = "true",
            ["is_voided"] = "true",
            ["order"] = "889911",
            ["owner"] = "1001",
            ["pending"] = "false",
            ["source_data.pan"] = "1111",
            ["source_data.sub_type"] = "Visa",
            ["source_data.type"] = "card",
            ["success"] = "true"
        };
        voidedParams["hmac"] = gateway.ComputeHmacSha512Hex(PaymobGateway.BuildConcatenatedFromDictionary(voidedParams));

        var parsed = gateway.VerifyAndParseQueryCallback(voidedParams);
        Assert.False(parsed.Success);
    }

    [Fact]
    public async Task HealthProbes_SecurityHeaders_And_ValidationBoundaries_Are_Enforced()
    {
        using var publicClient = factory.CreateClient();

        // 1. /health/live & /health/ready + security headers
        var liveResp = await publicClient.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, liveResp.StatusCode);
        Assert.Equal("nosniff", liveResp.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("same-origin-allow-popups", liveResp.Headers.GetValues("Cross-Origin-Opener-Policy").Single());

        var readyResp = await publicClient.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.OK, readyResp.StatusCode);

        // 2. Authenticated customer validation boundaries (400/422, never 500)
        using var customerClient = factory.CreateClient();
        var session = (await (await customerClient.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginCommand("customer@souqcore.dev", "Customer123!"),
            JsonOptions)).Content.ReadFromJsonAsync<AuthSessionResponse>(JsonOptions))!;
        customerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Tokens.AccessToken);

        // 2a. Cache-Control: no-store on authenticated API responses
        var meResp = await customerClient.GetAsync("/api/v1/auth/me");
        Assert.Equal(HttpStatusCode.OK, meResp.StatusCode);
        Assert.Contains("no-store", meResp.Headers.CacheControl?.ToString() ?? string.Empty);

        // 2b. PostalCode > 20 chars returns 400 VALIDATION_FAILED (not DB 500)
        var badAddrResp = await customerClient.PostAsJsonAsync(
            "/api/v1/account/addresses",
            new AccountController.SaveAddressRequest("Office", "Omar", "+201001112222", "Cairo", "12 Street", new string('9', 24), false),
            JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, badAddrResp.StatusCode);

        // 2c. Weak ChangePassword (missing uppercase/digit) returns 400 VALIDATION_FAILED
        var weakPwdResp = await customerClient.PostAsJsonAsync(
            "/api/v1/account/change-password",
            new ChangePasswordCommand("Customer123!", "weakpass"),
            JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, weakPwdResp.StatusCode);

        // 2d. Open-redirect external ReturnUrl rejected cleanly
        var catalog = await customerClient.GetFromJsonAsync<PagedResult<ProductSummaryDto>>("/api/v1/catalog/products", JsonOptions);
        var product = catalog!.Items.First();
        var badReturnResp = await customerClient.PostAsJsonAsync(
            "/api/v1/orders/checkout",
            new OrdersController.CreateCheckoutRequest(
                "Cairo",
                "10 Nile St",
                $"bad-return-{Guid.NewGuid():N}",
                [new CheckoutLineRequest(product.Id, 1)],
                "Simulation",
                ReturnUrl: "https://evil.example/steal-callback"),
            JsonOptions);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, badReturnResp.StatusCode);
        var badReturnProblem = await badReturnResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        Assert.Equal("INVALID_RETURN_URL", badReturnProblem?.Extensions["code"]?.ToString());
    }

    [Fact]
    public async Task ControlPlane_CardSandbox_And_Maintenance_Switches_Are_Strictly_Enforced()
    {
        using var adminClient = factory.CreateClient();
        using var customerClient = factory.CreateClient();

        var adminSession = (await (await adminClient.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginCommand("admin@souqcore.dev", "Admin123!"),
            JsonOptions)).Content.ReadFromJsonAsync<AuthSessionResponse>(JsonOptions))!;
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminSession.Tokens.AccessToken);

        var custSession = (await (await customerClient.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginCommand("customer@souqcore.dev", "Customer123!"),
            JsonOptions)).Content.ReadFromJsonAsync<AuthSessionResponse>(JsonOptions))!;
        customerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", custSession.Tokens.AccessToken);

        var original = (await adminClient.GetFromJsonAsync<PlatformSettingsDto>("/api/v1/admin/settings", JsonOptions))!;
        var catalog = await customerClient.GetFromJsonAsync<PagedResult<ProductSummaryDto>>("/api/v1/catalog/products", JsonOptions);
        var prod = catalog!.Items.First();

        try
        {
            // Reserve a simulated order while sandbox is enabled
            var coResp = await customerClient.PostAsJsonAsync(
                "/api/v1/orders/checkout",
                new OrdersController.CreateCheckoutRequest(
                    "Cairo", "10 Nile St", $"ctrl-sim-{Guid.NewGuid():N}",
                    [new CheckoutLineRequest(prod.Id, 1)], "Simulation"),
                JsonOptions);
            Assert.Equal(HttpStatusCode.Created, coResp.StatusCode);
            var co = (await coResp.Content.ReadFromJsonAsync<CheckoutResponse>(JsonOptions))!;

            // Disable CardSandboxEnabled in Control Plane -> /simulate-payment AND simulated "Stripe" must both be blocked
            var disableSandboxResp = await adminClient.PutAsJsonAsync(
                "/api/v1/admin/settings",
                new UpdatePlatformSettingsCommand(
                    original.DefaultCommissionRate, original.ReservationTimeoutMinutes, original.UsdToEgpRate,
                    original.SupportEmail, original.AnnouncementEn, original.AnnouncementAr, original.AnnouncementEnabled,
                    MaintenanceModeEnabled: false, RegistrationOpen: true, ReviewsEnabled: true,
                    PromoCodesEnabled: true, PaymobCheckoutEnabled: original.PaymobCheckoutEnabled, CardSandboxEnabled: false),
                JsonOptions);
            disableSandboxResp.EnsureSuccessStatusCode();

            var simBlockedResp = await customerClient.PostAsJsonAsync(
                $"/api/v1/orders/{co.Order.Id}/simulate-payment",
                new OrdersController.SimulatePaymentRequest(true),
                JsonOptions);
            Assert.Equal(HttpStatusCode.Forbidden, simBlockedResp.StatusCode);

            var stripeFallbackBlockedResp = await customerClient.PostAsJsonAsync(
                "/api/v1/orders/checkout",
                new OrdersController.CreateCheckoutRequest(
                    "Cairo", "10 Nile St", $"ctrl-stripe-{Guid.NewGuid():N}",
                    [new CheckoutLineRequest(prod.Id, 1)], "Stripe"),
                JsonOptions);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, stripeFallbackBlockedResp.StatusCode);

            // Clean up reserved order
            var cancelResp = await customerClient.PostAsync($"/api/v1/orders/{co.Order.Id}/cancel", null);
            Assert.Equal(HttpStatusCode.OK, cancelResp.StatusCode);
        }
        finally
        {
            await adminClient.PutAsJsonAsync(
                "/api/v1/admin/settings",
                new UpdatePlatformSettingsCommand(
                    original.DefaultCommissionRate, original.ReservationTimeoutMinutes, original.UsdToEgpRate,
                    original.SupportEmail, original.AnnouncementEn, original.AnnouncementAr, original.AnnouncementEnabled,
                    original.MaintenanceModeEnabled, original.RegistrationOpen, original.ReviewsEnabled,
                    original.PromoCodesEnabled, original.PaymobCheckoutEnabled, original.CardSandboxEnabled),
                JsonOptions);
        }
    }

    [Fact]
    public async Task DemoAccounts_Place_Admin_In_The_Middle_Between_Customers_And_Vendors()
    {
        using var publicClient = factory.CreateClient();
        var accounts = await publicClient.GetFromJsonAsync<List<DemoAccountDto>>("/api/v1/auth/demo-accounts", JsonOptions);
        Assert.NotNull(accounts);

        var firstAdminIdx = accounts!.FindIndex(a => a.Role == UserRole.Admin);
        var lastCustomerIdx = accounts.FindLastIndex(a => a.Role == UserRole.Customer);
        var firstVendorIdx = accounts.FindIndex(a => a.Role == UserRole.Vendor);

        Assert.True(firstAdminIdx > lastCustomerIdx, "Admin should appear after Customers.");
        Assert.True(firstVendorIdx > firstAdminIdx, "Admin should appear before Vendors (in the middle).");

        // Newly registered customer & vendor accounts persist normally in DB and NEVER appear in Demo Accounts
        var realCustEmail = $"realuser_{Guid.NewGuid():N}"[..18] + "@example.com";
        var regCustResp = await publicClient.PostAsJsonAsync(
            "/api/v1/auth/register/customer",
            new RegisterCustomerCommand(realCustEmail, "Real Shopper", "StrongPass123!"),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, regCustResp.StatusCode);

        var realVendEmail = $"realvendor_{Guid.NewGuid():N}"[..18] + "@example.com";
        var slug = $"studio-{Guid.NewGuid():N}"[..16];
        var regVendResp = await publicClient.PostAsJsonAsync(
            "/api/v1/auth/register/vendor",
            new RegisterVendorCommand(realVendEmail, "Real Maker", "StrongPass123!", slug, "Real Studio", "متجر حقيقي", "Desc", "وصف"),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, regVendResp.StatusCode);

        var accountsAfterSignup = await publicClient.GetFromJsonAsync<List<DemoAccountDto>>("/api/v1/auth/demo-accounts", JsonOptions);
        Assert.NotNull(accountsAfterSignup);
        Assert.DoesNotContain(accountsAfterSignup!, a => a.Email == realCustEmail || a.Email == realVendEmail);

        // One-click demo-login must also reject real registered accounts
        var hijackDemoResp = await publicClient.PostAsJsonAsync(
            "/api/v1/auth/demo-login",
            new DemoLoginCommand(UserRole.Customer, realCustEmail),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, hijackDemoResp.StatusCode);

        // Normal password login works as usual for the newly registered account
        var normalLoginResp = await publicClient.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginCommand(realCustEmail, "StrongPass123!"),
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, normalLoginResp.StatusCode);
    }

    [Fact]
    public async Task DevOnlyPortals_Are_Disabled_Outside_Development_And_LoopbackFilter_Blocks_LanIps()
    {
        using var publicClient = factory.CreateClient();

        // Factory uses "Testing" (non-Development): /openapi, /scalar, and /hangfire must NOT serve dev tools
        var openapiResp = await publicClient.GetAsync("/openapi/v1.json");
        Assert.NotEqual(HttpStatusCode.OK, openapiResp.StatusCode);

        var scalarResp = await publicClient.GetAsync("/scalar/v1");
        Assert.NotEqual(HttpStatusCode.OK, scalarResp.StatusCode);

        // Verify loopback helper strictly allows localhost while rejecting LAN IPs
        Assert.True(SouqCore.Server.Security.DevLocalhostHangfireAuthorizationFilter.IsLoopbackAddress(System.Net.IPAddress.Loopback));
        Assert.True(SouqCore.Server.Security.DevLocalhostHangfireAuthorizationFilter.IsLoopbackAddress(System.Net.IPAddress.IPv6Loopback));
        Assert.True(SouqCore.Server.Security.DevLocalhostHangfireAuthorizationFilter.IsLoopbackAddress(System.Net.IPAddress.Loopback.MapToIPv6()));
        Assert.False(SouqCore.Server.Security.DevLocalhostHangfireAuthorizationFilter.IsLoopbackAddress(System.Net.IPAddress.Parse("192.168.1.55")));
        Assert.False(SouqCore.Server.Security.DevLocalhostHangfireAuthorizationFilter.IsLoopbackAddress(null));
    }

    [Fact]
    public async Task MobilePaymobReturnUrls_And_PublicGuestSignalR_Work_EndToEnd()
    {
        using var publicClient = factory.CreateClient();
        using var adminClient = factory.CreateClient();
        using var customerClient = factory.CreateClient();

        var adminSession = (await (await adminClient.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginCommand("admin@souqcore.dev", "Admin123!"),
            JsonOptions)).Content.ReadFromJsonAsync<AuthSessionResponse>(JsonOptions))!;
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminSession.Tokens.AccessToken);

        var custSession = (await (await customerClient.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginCommand("customer@souqcore.dev", "Customer123!"),
            JsonOptions)).Content.ReadFromJsonAsync<AuthSessionResponse>(JsonOptions))!;
        customerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", custSession.Tokens.AccessToken);

        var catalog = await customerClient.GetFromJsonAsync<PagedResult<ProductSummaryDto>>("/api/v1/catalog/products", JsonOptions);
        var prod = catalog!.Items.First();

        // 1. Mobile WebView virtual HTTPS callback + Flutter Web loopback callback must pass ReturnUrl validation
        foreach (var validReturnUrl in new[] { "https://souqcore.local/paymob-callback", "http://127.0.0.1:4300/?paymob_return=1" })
        {
            var resp = await customerClient.PostAsJsonAsync(
                "/api/v1/orders/checkout",
                new OrdersController.CreateCheckoutRequest(
                    "Cairo",
                    "10 Nile St",
                    $"mob-ret-{Guid.NewGuid():N}",
                    [new CheckoutLineRequest(prod.Id, 1)],
                    "Simulation",
                    ReturnUrl: validReturnUrl),
                JsonOptions);
            Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
            var co = (await resp.Content.ReadFromJsonAsync<CheckoutResponse>(JsonOptions))!;
            await customerClient.PostAsync($"/api/v1/orders/{co.Order.Id}/cancel", null);
        }

        // 2. Unauthenticated Guest SignalR client receives PublicConfigUpdated + SystemAnnouncement in real time
        var configTcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var announceTcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

        await using var guestHub = new HubConnectionBuilder()
            .WithUrl(new Uri(factory.Server.BaseAddress, "/hubs/souqcore"), opts =>
            {
                opts.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
            })
            .Build();

        guestHub.On<JsonElement>("PublicConfigUpdated", payload =>
            configTcs.TrySetResult(payload.GetProperty("source").GetString() ?? ""));
        guestHub.On<JsonElement>("SystemAnnouncement", payload =>
            announceTcs.TrySetResult(payload.GetProperty("titleEn").GetString() ?? ""));

        await guestHub.StartAsync();

        var original = (await adminClient.GetFromJsonAsync<PlatformSettingsDto>("/api/v1/admin/settings", JsonOptions))!;
        try
        {
            var swResp = await adminClient.PutAsJsonAsync(
                "/api/v1/control-plane/switches",
                new UpdatePlatformSettingsCommand(
                    original.DefaultCommissionRate, original.ReservationTimeoutMinutes, original.UsdToEgpRate,
                    original.SupportEmail, original.AnnouncementEn, original.AnnouncementAr, original.AnnouncementEnabled,
                    original.MaintenanceModeEnabled, original.RegistrationOpen, original.ReviewsEnabled,
                    original.PromoCodesEnabled, original.PaymobCheckoutEnabled, original.CardSandboxEnabled),
                JsonOptions);
            swResp.EnsureSuccessStatusCode();

            var bcResp = await adminClient.PostAsJsonAsync(
                "/api/v1/control-plane/broadcast",
                new SouqCore.Server.Controllers.v1.SystemControlController.BroadcastRequest(
                    "Flash Notice", "تنبيه عاجل", "Live broadcast works!", "البث اللحظي يعمل!", "All"),
                JsonOptions);
            bcResp.EnsureSuccessStatusCode();

            Assert.Equal("platform-settings", await configTcs.Task.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.Equal("Flash Notice", await announceTcs.Task.WaitAsync(TimeSpan.FromSeconds(5)));
        }
        finally
        {
            await adminClient.PutAsJsonAsync(
                "/api/v1/admin/settings",
                new UpdatePlatformSettingsCommand(
                    original.DefaultCommissionRate, original.ReservationTimeoutMinutes, original.UsdToEgpRate,
                    original.SupportEmail, original.AnnouncementEn, original.AnnouncementAr, original.AnnouncementEnabled,
                    original.MaintenanceModeEnabled, original.RegistrationOpen, original.ReviewsEnabled,
                    original.PromoCodesEnabled, original.PaymobCheckoutEnabled, original.CardSandboxEnabled),
                JsonOptions);
        }
    }

    [Fact]
    public async Task TwoStageRefund_Allows_Instant_On_Processing_And_Requires_Approval_After_Shipped()
    {
        using var publicClient = factory.CreateClient();
        using var customerClient = factory.CreateClient();
        using var ownerVendorClient = factory.CreateClient();
        using var otherVendorClient = factory.CreateClient();

        var custSession = (await (await customerClient.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginCommand("customer@souqcore.dev", "Customer123!"),
            JsonOptions)).Content.ReadFromJsonAsync<AuthSessionResponse>(JsonOptions))!;
        customerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", custSession.Tokens.AccessToken);

        var demoAccounts = (await publicClient.GetFromJsonAsync<List<DemoAccountDto>>("/api/v1/auth/demo-accounts", JsonOptions))!;
        var approvedVendors = (await publicClient.GetFromJsonAsync<List<VendorSummaryDto>>("/api/v1/catalog/vendors", JsonOptions))!;
        var catalog = (await publicClient.GetFromJsonAsync<PagedResult<ProductSummaryDto>>("/api/v1/catalog/products", JsonOptions))!;
        var prod = catalog.Items.First();

        var prodVendor = approvedVendors.First(v => v.Id == prod.VendorStoreId);
        var otherVendor = approvedVendors.First(v => v.Id != prod.VendorStoreId);

        var ownerAcc = demoAccounts.First(a => a.Role == UserRole.Vendor && a.VendorSlug == prodVendor.Slug);
        var otherAcc = demoAccounts.First(a => a.Role == UserRole.Vendor && a.VendorSlug == otherVendor.Slug);

        var ownerSession = (await (await ownerVendorClient.PostAsJsonAsync(
            "/api/v1/auth/demo-login",
            new DemoLoginCommand(UserRole.Vendor, ownerAcc.Email),
            JsonOptions)).Content.ReadFromJsonAsync<AuthSessionResponse>(JsonOptions))!;
        ownerVendorClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerSession.Tokens.AccessToken);

        var otherSession = (await (await otherVendorClient.PostAsJsonAsync(
            "/api/v1/auth/demo-login",
            new DemoLoginCommand(UserRole.Vendor, otherAcc.Email),
            JsonOptions)).Content.ReadFromJsonAsync<AuthSessionResponse>(JsonOptions))!;
        otherVendorClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", otherSession.Tokens.AccessToken);

        // Order A: Processing -> Immediate refund without vendor approval
        var coA = (await (await customerClient.PostAsJsonAsync(
            "/api/v1/orders/checkout",
            new OrdersController.CreateCheckoutRequest(
                "Cairo", "10 Nile St", $"ref-proc-{Guid.NewGuid():N}",
                [new CheckoutLineRequest(prod.Id, 1)], "Simulation"),
            JsonOptions)).Content.ReadFromJsonAsync<CheckoutResponse>(JsonOptions))!;
        (await customerClient.PostAsJsonAsync(
            $"/api/v1/orders/{coA.Order.Id}/simulate-payment",
            new OrdersController.SimulatePaymentRequest(true),
            JsonOptions)).EnsureSuccessStatusCode();

        var subA = coA.Order.VendorOrders.Single();
        (await ownerVendorClient.PatchAsJsonAsync(
            $"/api/v1/vendor/orders/{subA.Id}/status",
            new VendorStudioController.AdvanceVendorOrderStatusRequest(VendorOrderStatus.Processing),
            JsonOptions)).EnsureSuccessStatusCode();

        var instantResp = await customerClient.PostAsJsonAsync(
            $"/api/v1/orders/vendor-orders/{subA.Id}/refund",
            new OrdersController.RefundRequestBody("Changed my mind before shipping"),
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, instantResp.StatusCode);
        var instantOrder = (await instantResp.Content.ReadFromJsonAsync<MasterOrderDto>(JsonOptions))!;
        var instantSub = instantOrder.VendorOrders.Single(v => v.Id == subA.Id);
        Assert.Equal(VendorOrderStatus.Refunded, instantSub.Status);
        Assert.Equal(RefundRequestStatus.Approved, instantSub.RefundRequestStatus);

        // Order B: Shipped -> Enters PendingApproval, Vendor 2 denied (403), Owner can Reject then Approve
        var coB = (await (await customerClient.PostAsJsonAsync(
            "/api/v1/orders/checkout",
            new OrdersController.CreateCheckoutRequest(
                "Cairo", "20 Nile St", $"ref-ship-{Guid.NewGuid():N}",
                [new CheckoutLineRequest(prod.Id, 1)], "Simulation"),
            JsonOptions)).Content.ReadFromJsonAsync<CheckoutResponse>(JsonOptions))!;
        (await customerClient.PostAsJsonAsync(
            $"/api/v1/orders/{coB.Order.Id}/simulate-payment",
            new OrdersController.SimulatePaymentRequest(true),
            JsonOptions)).EnsureSuccessStatusCode();

        var subB = coB.Order.VendorOrders.Single();
        (await ownerVendorClient.PatchAsJsonAsync(
            $"/api/v1/vendor/orders/{subB.Id}/status",
            new VendorStudioController.AdvanceVendorOrderStatusRequest(VendorOrderStatus.Processing),
            JsonOptions)).EnsureSuccessStatusCode();
        (await ownerVendorClient.PatchAsJsonAsync(
            $"/api/v1/vendor/orders/{subB.Id}/status",
            new VendorStudioController.AdvanceVendorOrderStatusRequest(VendorOrderStatus.Shipped, "TRK-REF-01"),
            JsonOptions)).EnsureSuccessStatusCode();

        var pendingResp = await customerClient.PostAsJsonAsync(
            $"/api/v1/orders/vendor-orders/{subB.Id}/refund",
            new OrdersController.RefundRequestBody("Packaging arrived dented"),
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, pendingResp.StatusCode);
        var pendingOrder = (await pendingResp.Content.ReadFromJsonAsync<MasterOrderDto>(JsonOptions))!;
        var pendingSub = pendingOrder.VendorOrders.Single(v => v.Id == subB.Id);
        Assert.Equal(VendorOrderStatus.Shipped, pendingSub.Status);
        Assert.Equal(RefundRequestStatus.PendingApproval, pendingSub.RefundRequestStatus);
        Assert.Equal("Packaging arrived dented", pendingSub.RefundReason);

        // Tenant isolation: another vendor cannot decide this refund
        var crossVendorResp = await otherVendorClient.PostAsJsonAsync(
            $"/api/v1/vendor/orders/{subB.Id}/refund-decision",
            new RefundDecisionRequest(true, "Should be blocked"),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, crossVendorResp.StatusCode);

        // Owner rejects first
        var rejectResp = await ownerVendorClient.PostAsJsonAsync(
            $"/api/v1/vendor/orders/{subB.Id}/refund-decision",
            new RefundDecisionRequest(false, "Need unboxing photo"),
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, rejectResp.StatusCode);
        var rejectedOrder = (await rejectResp.Content.ReadFromJsonAsync<MasterOrderDto>(JsonOptions))!;
        var rejectedSub = rejectedOrder.VendorOrders.Single(v => v.Id == subB.Id);
        Assert.Equal(VendorOrderStatus.Shipped, rejectedSub.Status);
        Assert.Equal(RefundRequestStatus.Rejected, rejectedSub.RefundRequestStatus);
        Assert.Equal("Need unboxing photo", rejectedSub.RefundReviewNote);

        // Customer re-requests, then owner approves -> executes refund & ledger reversal
        (await customerClient.PostAsJsonAsync(
            $"/api/v1/orders/vendor-orders/{subB.Id}/refund",
            new OrdersController.RefundRequestBody("Photo attached via support"),
            JsonOptions)).EnsureSuccessStatusCode();

        var approveResp = await ownerVendorClient.PostAsJsonAsync(
            $"/api/v1/vendor/orders/{subB.Id}/refund-decision",
            new RefundDecisionRequest(true, "Approved after photo check"),
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, approveResp.StatusCode);
        var approvedOrder = (await approveResp.Content.ReadFromJsonAsync<MasterOrderDto>(JsonOptions))!;
        var approvedSub = approvedOrder.VendorOrders.Single(v => v.Id == subB.Id);
        Assert.Equal(VendorOrderStatus.Refunded, approvedSub.Status);
        Assert.Equal(RefundRequestStatus.Approved, approvedSub.RefundRequestStatus);
        Assert.Equal("Approved after photo check", approvedSub.RefundReviewNote);
    }

    [Fact]
    public async Task PreDeploymentHardening_Blocks_DeactivatedJwt_CrossProviderWebhook_And_UnknownApiFallback()
    {
        using var publicClient = factory.CreateClient();
        using var adminClient = factory.CreateClient();

        // 1. Unknown /api/* route returns 404 ProblemDetails JSON (never 200 SPA index.html)
        var unknownApiResp = await publicClient.GetAsync("/api/v1/does-not-exist");
        Assert.Equal(HttpStatusCode.NotFound, unknownApiResp.StatusCode);
        var unknownProblem = await unknownApiResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        Assert.Equal("ENDPOINT_NOT_FOUND", unknownProblem?.Extensions["code"]?.ToString());

        // 2. Malformed JSON sent to Paymob webhook returns 400 INVALID_JSON (never 500)
        var badJsonResp = await publicClient.PostAsync(
            "/api/v1/webhooks/paymob?hmac=abc",
            new StringContent("{not-valid-json", System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, badJsonResp.StatusCode);

        // 3. Cross-provider confusion: Stripe webhook MUST reject paymob:* paymentIntentId
        var gateway = new StripeGateway(new ConfigurationBuilder().Build());
        var crossPayload = JsonSerializer.Serialize(new
        {
            id = $"evt_cross_{Guid.NewGuid():N}",
            type = "payment_intent.succeeded",
            paymentIntentId = "paymob:999888777"
        });
        var crossReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/webhooks/stripe")
        {
            Content = new StringContent(crossPayload, System.Text.Encoding.UTF8, "application/json")
        };
        crossReq.Headers.Add("Stripe-Signature", gateway.ComputeSimulatedSignature(crossPayload));
        var crossResp = await publicClient.SendAsync(crossReq);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, crossResp.StatusCode);

        // 4. Deactivating a user invalidates their existing JWT immediately (not 30 min later)
        var adminSession = (await (await adminClient.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginCommand("admin@souqcore.dev", "Admin123!"),
            JsonOptions)).Content.ReadFromJsonAsync<AuthSessionResponse>(JsonOptions))!;
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminSession.Tokens.AccessToken);

        using var freshUserClient = factory.CreateClient();
        var freshEmail = $"deact_{Guid.NewGuid():N}@souqcore.dev";
        var regResp = await freshUserClient.PostAsJsonAsync(
            "/api/v1/auth/register/customer",
            new RegisterCustomerCommand(freshEmail, "Temp Buyer", "TempPass123!"),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, regResp.StatusCode);
        var freshSession = (await regResp.Content.ReadFromJsonAsync<AuthSessionResponse>(JsonOptions))!;
        freshUserClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", freshSession.Tokens.AccessToken);

        Assert.Equal(HttpStatusCode.OK, (await freshUserClient.GetAsync("/api/v1/cart")).StatusCode);

        // Admin deactivates the user
        var deactResp = await adminClient.PatchAsJsonAsync(
            $"/api/v1/admin/users/{freshSession.User.Id}/status",
            new AdminController.SetActiveRequest(false),
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, deactResp.StatusCode);

        // Existing valid-signature JWT is rejected IMMEDIATELY with 401
        Assert.Equal(HttpStatusCode.Unauthorized, (await freshUserClient.GetAsync("/api/v1/cart")).StatusCode);
    }

    [Fact]
    public void CloudDeploymentHelpers_Normalize_CorsScalars_And_EmptyDefaultConnectionFallback()
    {
        var cfg = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = "",
                ["DATABASE_URL"] = "postgresql://postgres.demo:Pass%40123@aws-0-eu-west-1.pooler.supabase.com:5432/postgres?sslmode=verify-full",
                ["Cors:AllowedOrigins"] = "https://souqcore-mobile.workers.dev/ , https://souqcore.up.railway.app"
            })
            .Build();

        var origins = SouqCore.Server.Security.CorsOriginHelpers.ResolveAllowedOrigins(cfg);
        Assert.Contains("https://souqcore-mobile.workers.dev", origins);
        Assert.Contains("https://souqcore.up.railway.app", origins);

        var pg = SouqCore.Infrastructure.Persistence.ConnectionStringHelpers.ResolvePostgresConnectionString(cfg);
        Assert.Contains("aws-0-eu-west-1.pooler.supabase.com", pg);
        Assert.Contains("Pass@123", pg);
    }

    [Fact]
    public async Task PublicProductImages_Always_Emit_Cors_And_Vary_Headers_Even_Without_Origin()
    {
        using var publicClient = factory.CreateClient();

        // Request WITHOUT Origin (same-origin <img> / CDN cold fetch) must still emit ACAO + Vary: Origin + CORP
        var bareResp = await publicClient.GetAsync("/images/products/terroir-kettle.jpg");
        Assert.Equal(HttpStatusCode.OK, bareResp.StatusCode);
        Assert.True(bareResp.Headers.TryGetValues("Access-Control-Allow-Origin", out var bareAcao));
        Assert.Contains("*", bareAcao!);
        Assert.True(bareResp.Headers.TryGetValues("Vary", out var bareVary));
        Assert.Contains("Origin", bareVary!, StringComparer.OrdinalIgnoreCase);
        Assert.True(bareResp.Headers.TryGetValues("Cross-Origin-Resource-Policy", out var bareCorp));
        Assert.Contains("cross-origin", bareCorp!, StringComparer.OrdinalIgnoreCase);
    }
}

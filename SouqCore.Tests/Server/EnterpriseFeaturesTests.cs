using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using SouqCore.Application.Features.Account;
using SouqCore.Application.Features.Admin;
using SouqCore.Application.Features.Auth;
using SouqCore.Application.Features.Catalog;
using SouqCore.Application.Features.Orders;
using SouqCore.Application.Features.VendorStudio;
using SouqCore.Domain.Enums;
using SouqCore.Server.Controllers.v1;

namespace SouqCore.Tests.Server;

[Collection("SouqCoreApi")]
public sealed class EnterpriseFeaturesTests(SouqCoreApiFactory factory)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public async Task Customer_Settings_Addresses_Wishlist_Reviews_Notifications_And_Coupons_Work_EndToEnd()
    {
        using var customerClient = factory.CreateClient();
        var session = await LoginAsync(customerClient, "customer@souqcore.dev", "Customer123!");
        customerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Tokens.AccessToken);

        // 1. Account Settings + Addresses
        var settings = await customerClient.GetFromJsonAsync<AccountSettingsDto>("/api/v1/account/settings", JsonOptions);
        Assert.NotNull(settings);
        Assert.True(settings!.Addresses.Count >= 2);

        var updResp = await customerClient.PutAsJsonAsync(
            "/api/v1/account/settings",
            new UpdateAccountSettingsCommand(settings.FullName, "+20 100 999 0000", "ar", true, true),
            JsonOptions);
        updResp.EnsureSuccessStatusCode();
        var updated = (await updResp.Content.ReadFromJsonAsync<AccountSettingsDto>(JsonOptions))!;
        Assert.Equal("+20 100 999 0000", updated.PhoneNumber);
        Assert.Equal("ar", updated.PreferredLanguage);

        // Add and delete a custom address
        var addrResp = await customerClient.PostAsJsonAsync(
            "/api/v1/account/addresses",
            new AccountController.SaveAddressRequest("Studio Loft", "Omar Khaled", "+20 101 222 3333", "Alexandria", "42 Stanley Bridge", "21599", false),
            JsonOptions);
        addrResp.EnsureSuccessStatusCode();
        var addressesAfterAdd = (await addrResp.Content.ReadFromJsonAsync<IReadOnlyList<CustomerAddressDto>>(JsonOptions))!;
        var addedAddr = addressesAfterAdd.Single(a => a.Label == "Studio Loft");

        var delResp = await customerClient.DeleteAsync($"/api/v1/account/addresses/{addedAddr.Id}");
        delResp.EnsureSuccessStatusCode();

        // 2. Wishlist toggle
        var catalog = await customerClient.GetFromJsonAsync<PagedResult<ProductSummaryDto>>("/api/v1/catalog/products", JsonOptions);
        var targetProd = catalog!.Items.Single(p => p.Sku == "DAC-09");

        var toggleOn = await (await customerClient.PostAsync($"/api/v1/wishlist/{targetProd.Id}/toggle", null))
            .Content.ReadFromJsonAsync<WishlistToggleResult>(JsonOptions);
        Assert.True(toggleOn!.IsWishlisted);

        var wishlist = await customerClient.GetFromJsonAsync<IReadOnlyList<ProductSummaryDto>>("/api/v1/wishlist", JsonOptions);
        Assert.Contains(wishlist!, p => p.Id == targetProd.Id);

        // 3. Submit Product Review
        var reviewResp = await customerClient.PostAsJsonAsync(
            $"/api/v1/catalog/products/{targetProd.Id}/reviews",
            new CatalogController.SubmitReviewRequest(5, "Clean DAC stage", "Silky treble and zero background hiss."),
            JsonOptions);
        reviewResp.EnsureSuccessStatusCode();
        var revSummary = (await reviewResp.Content.ReadFromJsonAsync<ProductReviewsSummaryDto>(JsonOptions))!;
        Assert.Equal(5.0, revSummary.AverageRating);

        // 4. Coupon Validation + Discounted Checkout -> triggers persistent notification
        var couponPreview = await customerClient.GetFromJsonAsync<CouponPreviewDto>(
            $"/api/v1/catalog/coupons/validate?code=WELCOME10&subtotalUsd={targetProd.Price}",
            JsonOptions);
        Assert.Equal("WELCOME10", couponPreview!.Code);
        Assert.True(couponPreview.DiscountAmountUsd > 0m);

        var coResp = await customerClient.PostAsJsonAsync(
            "/api/v1/orders/checkout",
            new OrdersController.CreateCheckoutRequest(
                "Cairo", "15 Gezira St", $"coupon-e2e-{Guid.NewGuid():N}",
                [new CheckoutLineRequest(targetProd.Id, 1)], "Simulation", CouponCode: "WELCOME10"),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, coResp.StatusCode);
        var co = (await coResp.Content.ReadFromJsonAsync<CheckoutResponse>(JsonOptions))!;
        Assert.Equal("WELCOME10", co.Order.CouponCode);
        Assert.True(co.Order.DiscountAmount > 0m);
        Assert.Equal(targetProd.Price - co.Order.DiscountAmount, co.Order.TotalAmount);

        var payResp = await customerClient.PostAsJsonAsync(
            $"/api/v1/orders/{co.Order.Id}/simulate-payment",
            new OrdersController.SimulatePaymentRequest(true),
            JsonOptions);
        payResp.EnsureSuccessStatusCode();

        // Persistent notification recorded & mark-read works
        var notes = await customerClient.GetFromJsonAsync<NotificationsResponseDto>("/api/v1/notifications", JsonOptions);
        Assert.NotNull(notes);
        Assert.Contains(notes!.Items, n => n.TitleEn.Contains(co.Order.OrderNumber));

        var firstUnread = notes.Items.First(n => !n.IsRead);
        var markResp = await customerClient.PatchAsync($"/api/v1/notifications/{firstUnread.Id}/read", null);
        Assert.Equal(HttpStatusCode.NoContent, markResp.StatusCode);
    }

    [Fact]
    public async Task Vendor_Settings_And_Admin_Full_Governance_Suite_Work_EndToEnd()
    {
        using var vendorClient = factory.CreateClient();
        var vendorSession = await LoginAsync(vendorClient, "vendor.nord@souqcore.dev", "Vendor123!");
        vendorClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", vendorSession.Tokens.AccessToken);

        // Vendor updates store policies and support contact
        var vsResp = await vendorClient.PutAsJsonAsync(
            "/api/v1/vendor/settings",
            new UpdateVendorSettingsCommand(
                "Nord Audio",
                "نورد للصوتيات",
                "Precision studio headphones, monitors, and acoustic instruments.",
                "سماعات استوديو وأجهزة صوتية عالية الدقة.",
                "support@nordaudio.com",
                "+20 100 321 4455",
                "Cairo",
                null,
                30,
                1,
                true),
            JsonOptions);
        vsResp.EnsureSuccessStatusCode();
        var updatedStore = (await vsResp.Content.ReadFromJsonAsync<VendorSummaryDto>(JsonOptions))!;
        Assert.Equal(30, updatedStore.ReturnPolicyDays);
        Assert.Equal(1, updatedStore.EstimatedShippingDays);

        // Admin comprehensive governance suite
        using var adminClient = factory.CreateClient();
        var adminSession = await LoginAsync(adminClient, "admin@souqcore.dev", "Admin123!");
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminSession.Tokens.AccessToken);

        var users = await adminClient.GetFromJsonAsync<IReadOnlyList<AdminUserDto>>("/api/v1/admin/users", JsonOptions);
        Assert.True(users!.Count >= 6);

        // Admin cannot deactivate self -> 422 / 400
        var selfDeactResp = await adminClient.PatchAsJsonAsync(
            $"/api/v1/admin/users/{adminSession.User.Id}/status",
            new AdminController.SetActiveRequest(false),
            JsonOptions);
        Assert.False(selfDeactResp.IsSuccessStatusCode);

        var adminProducts = await adminClient.GetFromJsonAsync<IReadOnlyList<AdminProductDto>>("/api/v1/admin/catalog", JsonOptions);
        Assert.True(adminProducts!.Count >= 12);

        var adminOrders = await adminClient.GetFromJsonAsync<IReadOnlyList<AdminOrderSummaryDto>>("/api/v1/admin/orders", JsonOptions);
        Assert.NotNull(adminOrders);

        // Admin creates a new coupon and toggles it
        var code = $"VIP{Guid.NewGuid().ToString("N")[..5].ToUpperInvariant()}";
        var createCouponResp = await adminClient.PostAsJsonAsync(
            "/api/v1/admin/coupons",
            new CreateCouponCommand(code, CouponDiscountType.FixedUsd, 15m, 100m, 50, 30),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, createCouponResp.StatusCode);
        var coupon = (await createCouponResp.Content.ReadFromJsonAsync<CouponDto>(JsonOptions))!;
        Assert.True(coupon.IsActive);

        var toggleResp = await adminClient.PatchAsJsonAsync(
            $"/api/v1/admin/coupons/{coupon.Id}/toggle",
            new AdminController.SetActiveRequest(false),
            JsonOptions);
        toggleResp.EnsureSuccessStatusCode();
        var toggled = (await toggleResp.Content.ReadFromJsonAsync<CouponDto>(JsonOptions))!;
        Assert.False(toggled.IsActive);

        // Admin updates Platform Settings
        var psResp = await adminClient.PutAsJsonAsync(
            "/api/v1/admin/settings",
            new UpdatePlatformSettingsCommand(0.10m, 15, 50.00m, "concierge@souqcore.com", "Express Delivery Across Egypt", "توصيل سريع لجميع المحافظات", true),
            JsonOptions);
        psResp.EnsureSuccessStatusCode();
        var ps = (await psResp.Content.ReadFromJsonAsync<PlatformSettingsDto>(JsonOptions))!;
        Assert.Equal("Express Delivery Across Egypt", ps.AnnouncementEn);
    }

    [Fact]
    public async Task System_Control_Plane_Telemetry_Switches_And_Broadcast_Work_EndToEnd()
    {
        using var customerClient = factory.CreateClient();
        var customerSession = await LoginAsync(customerClient, "customer@souqcore.dev", "Customer123!");
        customerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", customerSession.Tokens.AccessToken);

        // Customer cannot access /api/v1/control-plane -> 403 Forbidden
        var blockedResp = await customerClient.GetAsync("/api/v1/control-plane/snapshot");
        Assert.Equal(HttpStatusCode.Forbidden, blockedResp.StatusCode);

        using var adminClient = factory.CreateClient();
        var adminSession = await LoginAsync(adminClient, "admin@souqcore.dev", "Admin123!");
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminSession.Tokens.AccessToken);

        // 1. Live Snapshot includes PostgreSQL table diagnostics (16 tables), traffic, runtime, switches, and integrations
        var snapshot = await adminClient.GetFromJsonAsync<SystemControlController.ControlPlaneSnapshotDto>(
            "/api/v1/control-plane/snapshot", JsonOptions);
        Assert.NotNull(snapshot);
        Assert.True(snapshot!.Database.Tables.Count >= 16);
        Assert.True(snapshot.Server.ProcessId > 0);
        Assert.True(snapshot.Integrations.AuthRateLimitPerMin > 0);
        Assert.True(snapshot.Integrations.CheckoutRateLimitPerMin > 0);

        // 2. Cache Probe & Jobs trigger succeed cleanly
        var probeResp = await adminClient.PostAsync("/api/v1/control-plane/cache/probe", null);
        probeResp.EnsureSuccessStatusCode();
        var outboxJobResp = await adminClient.PostAsync("/api/v1/control-plane/jobs/process-outbox", null);
        outboxJobResp.EnsureSuccessStatusCode();

        // 3. Toggle PromoCodesEnabled = false -> coupon validation is blocked live -> restore to true
        var disablePromoResp = await adminClient.PutAsJsonAsync(
            "/api/v1/control-plane/switches",
            new UpdatePlatformSettingsCommand(
                0.10m, 15, 50.00m, "concierge@souqcore.com",
                snapshot.Switches.AnnouncementEn, snapshot.Switches.AnnouncementAr, true,
                MaintenanceModeEnabled: false, RegistrationOpen: true, ReviewsEnabled: true,
                PromoCodesEnabled: false, PaymobCheckoutEnabled: true, CardSandboxEnabled: true),
            JsonOptions);
        disablePromoResp.EnsureSuccessStatusCode();

        var blockedPromo = await customerClient.GetAsync("/api/v1/catalog/coupons/validate?code=WELCOME10&subtotalUsd=100");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, blockedPromo.StatusCode);

        // Verify RuntimeTrafficTracker captured the real 422 status code (not a masked 200!)
        var afterErrorSnap = await adminClient.GetFromJsonAsync<SystemControlController.ControlPlaneSnapshotDto>(
            "/api/v1/control-plane/snapshot", JsonOptions);
        Assert.True(afterErrorSnap!.Traffic.ClientError4xx >= 1);
        Assert.Contains(afterErrorSnap.Traffic.RecentRequests, r => r.StatusCode == 422 && r.Path.Contains("/coupons/validate"));

        // Restore all defaults
        var restoreResp = await adminClient.PutAsJsonAsync(
            "/api/v1/control-plane/switches",
            new UpdatePlatformSettingsCommand(
                0.10m, 15, 50.00m, "concierge@souqcore.com",
                snapshot.Switches.AnnouncementEn, snapshot.Switches.AnnouncementAr, true,
                MaintenanceModeEnabled: false, RegistrationOpen: true, ReviewsEnabled: true,
                PromoCodesEnabled: true, PaymobCheckoutEnabled: true, CardSandboxEnabled: true),
            JsonOptions);
        restoreResp.EnsureSuccessStatusCode();

        // 4. Broadcast reaches users cleanly
        var broadcastResp = await adminClient.PostAsJsonAsync(
            "/api/v1/control-plane/broadcast",
            new SystemControlController.BroadcastRequest("System Notice", "إشعار نظام", "Scheduled check complete.", "اكتمل الفحص الدوري بنجاح.", "Customers"),
            JsonOptions);
        broadcastResp.EnsureSuccessStatusCode();
        var broadcast = (await broadcastResp.Content.ReadFromJsonAsync<SystemControlController.BroadcastResponse>(JsonOptions))!;
        Assert.True(broadcast.DeliveredCount >= 1);
    }

    private static async Task<AuthSessionResponse> LoginAsync(HttpClient client, string email, string password)
    {
        var resp = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginCommand(email, password), JsonOptions);
        resp.EnsureSuccessStatusCode();
        return (await resp.Content.ReadFromJsonAsync<AuthSessionResponse>(JsonOptions))!;
    }
}

using System.Text.Json;
using SouqCore.Application.Common;
using SouqCore.Application.Features.Admin;
using SouqCore.Application.Features.Auth;
using SouqCore.Application.Features.Carts;
using SouqCore.Application.Features.Catalog;
using SouqCore.Application.Features.Orders;
using SouqCore.Application.Features.VendorStudio;
using SouqCore.Domain.Common;
using SouqCore.Domain.Entities;
using SouqCore.Domain.Enums;

namespace SouqCore.Tests.Application;

public class MultiVendorCheckoutAndStripeTests
{
    [Fact]
    public async Task EndToEnd_MultiVendor_Checkout_Idempotency_Webhook_And_Concurrency_Work_Cleanly()
    {
        using var harness = new TestAppHarness();
        var admin = User.Create("admin@souqcore.dev", "Admin", "HASH::Admin123!", UserRole.Admin, harness.Clock.UtcNow);
        await harness.Store.AddAsync(admin);

        var buyer1 = await harness.Dispatcher.SendCommandAsync(
            new RegisterCustomerCommand("buyer1@souqcore.dev", "Omar", "Buyer123!"));
        var buyer2 = await harness.Dispatcher.SendCommandAsync(
            new RegisterCustomerCommand("buyer2@souqcore.dev", "Sara", "Buyer123!"));

        var v1 = await harness.Dispatcher.SendCommandAsync(
            new RegisterVendorCommand("v1@souqcore.dev", "V1", "Vendor123!", "nord-audio", "Nord Audio", "نورد", "EN", "AR"));
        var v2 = await harness.Dispatcher.SendCommandAsync(
            new RegisterVendorCommand("v2@souqcore.dev", "V2", "Vendor123!", "kinetik", "Kinetik Lab", "كينتيك", "EN", "AR"));

        // Admin approves both vendors
        harness.ActAs(admin.Id, UserRole.Admin);
        await harness.Dispatcher.SendCommandAsync(new ReviewVendorStatusCommand(v1.User.VendorStoreId!.Value, Approve: true));
        await harness.Dispatcher.SendCommandAsync(new ReviewVendorStatusCommand(v2.User.VendorStoreId!.Value, Approve: true));

        // Vendors list products (v2 has only 1 unit left)
        harness.ActAs(v1.User.Id, UserRole.Vendor, v1.User.VendorStoreId);
        var p1 = await harness.Dispatcher.SendCommandAsync(
            new CreateProductCommand("AURA-01", "AURA Headphones", "سماعات أورا", "Audio", "Ref", "مرجعي", 240m, "USD", "aura.jpg", 3, 1));

        harness.ActAs(v2.User.Id, UserRole.Vendor, v2.User.VendorStoreId);
        var p2 = await harness.Dispatcher.SendCommandAsync(
            new CreateProductCommand("K65-DECK", "K-65 Keyboard", "كيبورد", "Workspace", "CNC", "ألمنيوم", 160m, "USD", "k65.jpg", 1, 1));

        // Public catalog search works anonymously
        harness.ActAsAnonymous();
        var catalog = await harness.Dispatcher.SendQueryAsync(new SearchProductsQuery(InStockOnly: true));
        Assert.Equal(2, catalog.TotalCount);

        // Buyer 1 adds both to cart and previews vendor split
        harness.ActAs(buyer1.User.Id, UserRole.Customer);
        await harness.Dispatcher.SendCommandAsync(new AddToCartCommand(p1.Id, 1));
        var cart = await harness.Dispatcher.SendCommandAsync(new AddToCartCommand(p2.Id, 1));
        Assert.Equal(2, cart.VendorGroups.Count);
        Assert.Equal(400m, cart.TotalAmount);

        // Checkout creates MasterOrder + 2 SubOrders + reserves stock + triggers LowStock alert
        var checkout = await harness.Dispatcher.SendCommandAsync(
            new CreateCheckoutCommand("Cairo", "15 Zamalek St", "idem-checkout-001"));
        Assert.False(checkout.IsIdempotentReplay);
        Assert.Equal(2, checkout.Order.VendorOrders.Count);
        Assert.Equal(400m, checkout.Order.TotalAmount);
        Assert.Equal(1, harness.Stripe.PaymentIntentCallCount);
        Assert.Contains(harness.Realtime.Notifications, n => n == "LowStock:K65-DECK:0");

        // Replaying the exact same Idempotency-Key returns cached response without double charge/reserve
        var replay = await harness.Dispatcher.SendCommandAsync(
            new CreateCheckoutCommand("Cairo", "15 Zamalek St", "idem-checkout-001"));
        Assert.True(replay.IsIdempotentReplay);
        Assert.Equal(checkout.Order.Id, replay.Order.Id);
        Assert.Equal(1, harness.Stripe.PaymentIntentCallCount);

        // Reusing same key with different shipping address throws IDEMPOTENCY_PAYLOAD_MISMATCH
        var mismatchEx = await Assert.ThrowsAsync<DomainRuleViolationException>(() =>
            harness.Dispatcher.SendCommandAsync(
                new CreateCheckoutCommand("Alexandria", "Different Address", "idem-checkout-001")));
        Assert.Equal("IDEMPOTENCY_PAYLOAD_MISMATCH", mismatchEx.Code);

        // Buyer 2 tries to buy the last K65-DECK -> blocked with InsufficientStockException
        harness.ActAs(buyer2.User.Id, UserRole.Customer);
        var stockEx = await Assert.ThrowsAsync<InsufficientStockException>(() =>
            harness.Dispatcher.SendCommandAsync(
                new CreateCheckoutCommand("Giza", "Dokki", "idem-buyer2-001", [new CheckoutLineRequest(p2.Id, 1)])));
        Assert.Equal("STOCK_INSUFFICIENT", stockEx.Code);

        // Stripe webhook confirms payment
        var webhookPayload = JsonSerializer.Serialize(new
        {
            id = "evt_stripe_001",
            type = "payment_intent.succeeded",
            paymentIntentId = checkout.Order.StripePaymentIntentId
        });
        var whResult = await harness.Dispatcher.SendCommandAsync(new ProcessStripeWebhookCommand(webhookPayload, "sig"));
        Assert.False(whResult.AlreadyProcessed);

        // Duplicate webhook is ignored idempotently
        var whDup = await harness.Dispatcher.SendCommandAsync(new ProcessStripeWebhookCommand(webhookPayload, "sig"));
        Assert.True(whDup.AlreadyProcessed);

        // Verify Vendor 1 Ledger = 90% of $240 = $216, Platform Commission = 10% of $400 = $40
        harness.ActAs(v1.User.Id, UserRole.Vendor, v1.User.VendorStoreId);
        var v1Dash = await harness.Dispatcher.SendQueryAsync(new GetVendorDashboardQuery());
        Assert.Equal(216m, v1Dash.NetBalance);
        Assert.Equal(24m, v1Dash.TotalPlatformFees);

        harness.ActAs(admin.Id, UserRole.Admin);
        var adminDash = await harness.Dispatcher.SendQueryAsync(new GetAdminDashboardQuery());
        Assert.Equal(400m, adminDash.GrossMerchandiseVolume);
        Assert.Equal(40m, adminDash.NetPlatformCommission);
        Assert.Single(adminDash.RecentWebhooks);
    }
}

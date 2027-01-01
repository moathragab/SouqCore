using System.Text.Json;
using SouqCore.Application.Abstractions;
using SouqCore.Application.Common;
using SouqCore.Application.Features.Admin;
using SouqCore.Application.Features.Auth;
using SouqCore.Application.Features.Carts;
using SouqCore.Application.Features.Orders;
using SouqCore.Application.Features.VendorStudio;
using SouqCore.Domain.Common;
using SouqCore.Domain.Entities;
using SouqCore.Domain.Enums;

namespace SouqCore.Tests.Application;

public class AuditHardeningEdgeCaseTests
{
    [Fact]
    public async Task RefreshToken_Rotation_And_Reuse_Attack_Detection_Revoke_All_Sessions()
    {
        using var harness = new TestAppHarness();
        var session1 = await harness.Dispatcher.SendCommandAsync(
            new RegisterCustomerCommand("sec@souqcore.dev", "Security Tester", "Strong123!"));

        var session2 = await harness.Dispatcher.SendCommandAsync(
            new RefreshTokenCommand(session1.Tokens.RefreshToken));
        Assert.NotEqual(session1.Tokens.RefreshToken, session2.Tokens.RefreshToken);

        // Replaying the old rotated refresh token triggers reuse attack detection
        var reuseEx = await Assert.ThrowsAsync<UnauthorizedAppException>(() =>
            harness.Dispatcher.SendCommandAsync(new RefreshTokenCommand(session1.Tokens.RefreshToken)));
        Assert.Equal("REFRESH_TOKEN_REUSED", reuseEx.Code);

        // Even session2's newer token must now be revoked!
        var revokedEx = await Assert.ThrowsAsync<UnauthorizedAppException>(() =>
            harness.Dispatcher.SendCommandAsync(new RefreshTokenCommand(session2.Tokens.RefreshToken)));
        Assert.Equal("REFRESH_TOKEN_REUSED", revokedEx.Code);

        // Normal login + logout revokes the refresh token cleanly
        var session3 = await harness.Dispatcher.SendCommandAsync(new LoginCommand("sec@souqcore.dev", "Strong123!"));
        await harness.Dispatcher.SendCommandAsync(new LogoutCommand(session3.Tokens.RefreshToken));
        await Assert.ThrowsAsync<UnauthorizedAppException>(() =>
            harness.Dispatcher.SendCommandAsync(new RefreshTokenCommand(session3.Tokens.RefreshToken)));
    }

    [Fact]
    public async Task Google_OAuth_And_DemoAccounts_Query_Work_Cleanly()
    {
        using var harness = new TestAppHarness();
        harness.Google.NextResult = new GoogleUserInfo("google-sub-123", "google.buyer@souqcore.dev", "Google Buyer");

        var googleSession = await harness.Dispatcher.SendCommandAsync(
            new GoogleLoginCommand("valid-google-id-token-12345"));
        Assert.Equal(UserRole.Customer, googleSession.User.Role);
        Assert.Equal("google.buyer@souqcore.dev", googleSession.User.Email);

        var seededDemo = User.Create("customer@souqcore.dev", "Omar Khaled", "HASH::Customer123!", UserRole.Customer, harness.Clock.UtcNow);
        await harness.Store.AddAsync(seededDemo);

        var demos = await harness.Dispatcher.SendQueryAsync(new GetDemoAccountsQuery());
        Assert.Contains(demos, d => d.Email == "customer@souqcore.dev");
        Assert.DoesNotContain(demos, d => d.Email == "google.buyer@souqcore.dev");

        harness.DemoOptions.Enabled = false;
        var emptyDemos = await harness.Dispatcher.SendQueryAsync(new GetDemoAccountsQuery());
        Assert.Empty(emptyDemos);
    }

    [Fact]
    public async Task Stripe_Failure_Compensates_Stock_And_Preserves_Cart()
    {
        using var harness = new TestAppHarness();
        var admin = User.Create("admin@souqcore.dev", "Admin", "HASH::Admin123!", UserRole.Admin, harness.Clock.UtcNow);
        await harness.Store.AddAsync(admin);

        var buyer = await harness.Dispatcher.SendCommandAsync(
            new RegisterCustomerCommand("buyer@souqcore.dev", "Buyer", "Buyer123!"));
        var vendor = await harness.Dispatcher.SendCommandAsync(
            new RegisterVendorCommand("v@souqcore.dev", "Saga Owner", "Vendor123!", "shop-saga", "Shop", "متجر", "EN", "AR"));

        harness.ActAs(admin.Id, UserRole.Admin);
        await harness.Dispatcher.SendCommandAsync(new ReviewVendorStatusCommand(vendor.User.VendorStoreId!.Value, Approve: true));

        harness.ActAs(vendor.User.Id, UserRole.Vendor, vendor.User.VendorStoreId);
        var product = await harness.Dispatcher.SendCommandAsync(
            new CreateProductCommand("SAGA-01", "Camera", "كاميرا", "Photo", "EN", "AR", 500m, "USD", "cam.jpg", 2, 1));

        harness.ActAs(buyer.User.Id, UserRole.Customer);
        await harness.Dispatcher.SendCommandAsync(new AddToCartCommand(product.Id, 2));

        // Simulate Stripe outage during checkout
        harness.Stripe.FailNextCreatePaymentIntent = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            harness.Dispatcher.SendCommandAsync(new CreateCheckoutCommand("Cairo", "Maadi", "idem-saga-001")));

        // Stock must be fully restored and cart must remain intact!
        var inv = await harness.Store.GetByProductIdAsync(product.Id);
        Assert.Equal(2, inv!.AvailableQuantity);
        Assert.Equal(0, inv.ReservedQuantity);

        var cart = await harness.Dispatcher.SendQueryAsync(new GetMyCartQuery());
        Assert.Equal(2, cart.TotalItemCount);
    }

    [Fact]
    public async Task Late_Webhook_After_Expiry_AutoRefunds_And_Cancel_Order_And_PreShip_Refund_Restock()
    {
        using var harness = new TestAppHarness();
        var admin = User.Create("admin@souqcore.dev", "Admin", "HASH::Admin123!", UserRole.Admin, harness.Clock.UtcNow);
        await harness.Store.AddAsync(admin);

        var buyer = await harness.Dispatcher.SendCommandAsync(
            new RegisterCustomerCommand("buyer@souqcore.dev", "Buyer", "Buyer123!"));
        var vendor = await harness.Dispatcher.SendCommandAsync(
            new RegisterVendorCommand("v@souqcore.dev", "Late Owner", "Vendor123!", "shop-late", "Shop", "متجر", "EN", "AR"));

        harness.ActAs(admin.Id, UserRole.Admin);
        await harness.Dispatcher.SendCommandAsync(new ReviewVendorStatusCommand(vendor.User.VendorStoreId!.Value, Approve: true));

        harness.ActAs(vendor.User.Id, UserRole.Vendor, vendor.User.VendorStoreId);
        var product = await harness.Dispatcher.SendCommandAsync(
            new CreateProductCommand("LATE-01", "Kettle", "إبريق", "Coffee", "EN", "AR", 90m, "USD", "k.jpg", 5, 1));

        // 1) Duplicate ExplicitLines merge cleanly + Customer manual cancel restores stock
        harness.ActAs(buyer.User.Id, UserRole.Customer);
        var cancelOrder = await harness.Dispatcher.SendCommandAsync(
            new CreateCheckoutCommand(
                "Cairo",
                "Nasr City",
                "idem-merge-1",
                [new CheckoutLineRequest(product.Id, 1), new CheckoutLineRequest(product.Id, 2)]));
        Assert.Single(cancelOrder.Order.VendorOrders.Single().Items);
        Assert.Equal(3, cancelOrder.Order.VendorOrders.Single().Items.Single().Quantity);

        var cancelled = await harness.Dispatcher.SendCommandAsync(new CancelMyOrderCommand(cancelOrder.Order.Id));
        Assert.Equal(MasterOrderStatus.Cancelled, cancelled.Status);
        Assert.Equal(5, (await harness.Store.GetByProductIdAsync(product.Id))!.AvailableQuantity);

        // 2) Late webhook arriving after order was already cancelled triggers automatic refund
        var latePayload = JsonSerializer.Serialize(new
        {
            id = "evt_late_001",
            type = "payment_intent.succeeded",
            paymentIntentId = cancelOrder.Order.StripePaymentIntentId
        });
        var lateRes = await harness.Dispatcher.SendCommandAsync(new ProcessStripeWebhookCommand(latePayload, "sig"));
        Assert.True(lateRes.LatePaymentRefundTriggered);
        Assert.Equal(1, harness.Stripe.RefundCallCount);

        // Late payment capture + auto-refund MUST appear as balanced ledger entries so gateway statements reconcile!
        var lateLedger = (await ((ILedgerRepository)harness.Store).ListAllAsync())
            .Where(e => e.MasterOrderId == cancelOrder.Order.Id)
            .ToList();
        Assert.Equal(4, lateLedger.Count);
        Assert.Equal(243m, lateLedger.Single(e => e.EntryType == LedgerEntryType.SaleCredit).SignedAmount);
        Assert.Equal(27m, lateLedger.Single(e => e.EntryType == LedgerEntryType.PlatformFee).SignedAmount);
        Assert.Equal(-243m, lateLedger.Single(e => e.EntryType == LedgerEntryType.RefundReversal).SignedAmount);
        Assert.Equal(-27m, lateLedger.Single(e => e.EntryType == LedgerEntryType.PlatformFeeReversal).SignedAmount);
        Assert.All(
            lateLedger.Where(e => e.EntryType is LedgerEntryType.SaleCredit or LedgerEntryType.PlatformFee),
            e => Assert.Equal(cancelOrder.Order.StripePaymentIntentId, e.ReferenceId));
        Assert.All(
            lateLedger.Where(e => e.EntryType is LedgerEntryType.RefundReversal or LedgerEntryType.PlatformFeeReversal),
            e => Assert.Equal("re_test_1", e.ReferenceId));
        Assert.Equal(0m, lateLedger.Sum(e => e.SignedAmount));

        // 3) Paid order refunded before shipping restocks inventory & zeroes vendor net fees
        var paidOrder = await harness.Dispatcher.SendCommandAsync(
            new CreateCheckoutCommand("Cairo", "Maadi", "idem-restock-1", [new CheckoutLineRequest(product.Id, 2)]));
        var payPayload = JsonSerializer.Serialize(new
        {
            id = "evt_pay_002",
            type = "payment_intent.succeeded",
            paymentIntentId = paidOrder.Order.StripePaymentIntentId
        });
        await harness.Dispatcher.SendCommandAsync(new ProcessStripeWebhookCommand(payPayload, "sig"));
        Assert.Equal(3, (await harness.Store.GetByProductIdAsync(product.Id))!.AvailableQuantity);

        var subId = paidOrder.Order.VendorOrders.Single().Id;
        await harness.Dispatcher.SendCommandAsync(new RequestVendorOrderRefundCommand(subId));
        Assert.Equal(5, (await harness.Store.GetByProductIdAsync(product.Id))!.AvailableQuantity);

        harness.ActAs(vendor.User.Id, UserRole.Vendor, vendor.User.VendorStoreId);
        var vDash = await harness.Dispatcher.SendQueryAsync(new GetVendorDashboardQuery());
        Assert.Equal(0m, vDash.NetBalance);
        Assert.Equal(0m, vDash.TotalPlatformFees);

        harness.ActAs(admin.Id, UserRole.Admin);
        var aDash = await harness.Dispatcher.SendQueryAsync(new GetAdminDashboardQuery());
        // Total captured = $270 (late capture) + $180 (paid order) = $450; Total refunded = $270 + $180 = $450; Net = $0
        Assert.Equal(450m, aDash.GrossMerchandiseVolume);
        Assert.Equal(450m, aDash.TotalRefundedVolume);
        Assert.Equal(0m, aDash.NetMerchandiseVolume);
        Assert.Equal(0m, aDash.NetPlatformCommission);
    }

    [Fact]
    public async Task Late_Paymob_Webhook_After_15Min_Expiry_AutoRefunds_And_Reconciles_Balanced_Ledger_Entries()
    {
        using var harness = new TestAppHarness();
        harness.Paymob.IsConfigured = true;

        var admin = User.Create("admin-pm@souqcore.dev", "Admin", "HASH::Admin123!", UserRole.Admin, harness.Clock.UtcNow);
        await harness.Store.AddAsync(admin);

        var buyer = await harness.Dispatcher.SendCommandAsync(
            new RegisterCustomerCommand("buyer-pm@souqcore.dev", "Paymob Buyer", "Buyer123!"));
        var vendor = await harness.Dispatcher.SendCommandAsync(
            new RegisterVendorCommand("v-pm@souqcore.dev", "Paymob Owner", "Vendor123!", "shop-paymob", "Shop PM", "متجر بايموب", "EN", "AR"));

        harness.ActAs(admin.Id, UserRole.Admin);
        await harness.Dispatcher.SendCommandAsync(new ReviewVendorStatusCommand(vendor.User.VendorStoreId!.Value, Approve: true));

        harness.ActAs(vendor.User.Id, UserRole.Vendor, vendor.User.VendorStoreId);
        var product = await harness.Dispatcher.SendCommandAsync(
            new CreateProductCommand("PM-LATE-01", "Grinder", "مطحنة", "Coffee", "EN", "AR", 90m, "USD", "g.jpg", 4, 1));

        // 1) Customer creates checkout via Paymob Intention and lets the 15-minute reservation expire
        harness.ActAs(buyer.User.Id, UserRole.Customer);
        var checkout = await harness.Dispatcher.SendCommandAsync(
            new CreateCheckoutCommand("Cairo", "Zamalek", "idem-paymob-late-1", [new CheckoutLineRequest(product.Id, 2)], PaymentProvider: "Paymob"));
        Assert.Equal("Paymob", checkout.PaymentProvider);
        Assert.StartsWith("paymob:", checkout.Order.StripePaymentIntentId);
        var paymobOrderId = long.Parse(checkout.Order.StripePaymentIntentId!["paymob:".Length..]);

        // Advance clock 16 minutes and run reservation expiry sweeper
        harness.Clock.UtcNow = harness.Clock.UtcNow.AddMinutes(16);
        var expiredCount = await harness.Dispatcher.SendCommandAsync(new ReleaseExpiredReservationsCommand());
        Assert.Equal(1, expiredCount);
        Assert.Equal(4, (await harness.Store.GetByProductIdAsync(product.Id))!.AvailableQuantity);

        // 2) Late Paymob capture webhook arrives after expiry -> auto-refunds + posts balanced ledger entries
        var paymobWebhookPayload = JsonSerializer.Serialize(new
        {
            eventId = "pm_evt_late_998877",
            paymobOrderId,
            merchantOrderReference = checkout.Order.OrderNumber,
            transactionId = "998877",
            success = true,
            pending = false,
            amountCents = 900000L, // $180 * 50 EGP * 100
            currency = "EGP"
        });

        var result = await harness.Dispatcher.SendCommandAsync(new ProcessPaymobWebhookCommand(paymobWebhookPayload, "hmac_ok"));
        Assert.False(result.AlreadyProcessed);
        Assert.True(result.LatePaymentRefundTriggered);
        Assert.Equal(1, harness.Paymob.RefundCallCount);

        // Replay of the exact same webhook must be strictly idempotent (no duplicate refund or ledger rows)
        var replay = await harness.Dispatcher.SendCommandAsync(new ProcessPaymobWebhookCommand(paymobWebhookPayload, "hmac_ok"));
        Assert.True(replay.AlreadyProcessed);
        Assert.Equal(1, harness.Paymob.RefundCallCount);

        // Verify balanced capture + auto-refund entries in the immutable ledger
        var entries = await ((ILedgerRepository)harness.Store).ListAllAsync();
        Assert.Equal(4, entries.Count);
        Assert.Equal(162m, entries.Single(e => e.EntryType == LedgerEntryType.SaleCredit).SignedAmount);
        Assert.Equal(18m, entries.Single(e => e.EntryType == LedgerEntryType.PlatformFee).SignedAmount);
        Assert.Equal(-162m, entries.Single(e => e.EntryType == LedgerEntryType.RefundReversal).SignedAmount);
        Assert.Equal(-18m, entries.Single(e => e.EntryType == LedgerEntryType.PlatformFeeReversal).SignedAmount);
        Assert.Equal("paymob_txn_998877", entries.Single(e => e.EntryType == LedgerEntryType.SaleCredit).ReferenceId);
        Assert.Equal("paymob_txn_998877", entries.Single(e => e.EntryType == LedgerEntryType.PlatformFee).ReferenceId);
        Assert.Equal("re_paymob_test_1", entries.Single(e => e.EntryType == LedgerEntryType.RefundReversal).ReferenceId);
        Assert.Equal("re_paymob_test_1", entries.Single(e => e.EntryType == LedgerEntryType.PlatformFeeReversal).ReferenceId);
        Assert.Equal(0m, entries.Sum(e => e.SignedAmount));

        // Verify Vendor & Admin dashboards reconcile cleanly to Paymob statement
        harness.ActAs(vendor.User.Id, UserRole.Vendor, vendor.User.VendorStoreId);
        var vDash = await harness.Dispatcher.SendQueryAsync(new GetVendorDashboardQuery());
        Assert.Equal(0m, vDash.NetBalance);
        Assert.Equal(0m, vDash.TotalPlatformFees);
        Assert.Equal(4, vDash.LedgerEntries.Count);

        harness.ActAs(admin.Id, UserRole.Admin);
        var aDash = await harness.Dispatcher.SendQueryAsync(new GetAdminDashboardQuery());
        Assert.Equal(180m, aDash.GrossMerchandiseVolume);
        Assert.Equal(180m, aDash.TotalRefundedVolume);
        Assert.Equal(0m, aDash.NetMerchandiseVolume);
        Assert.Equal(0m, aDash.NetPlatformCommission);
        Assert.Contains(aDash.RecentOutboxMessages, m => m.EventType == "LatePaymentAutoRefunded");
    }

    [Fact]
    public async Task Duplicate_Webhooks_Different_EventIds_Concurrent_And_Mid_Refund_Flow_Are_Strictly_Idempotent()
    {
        using var harness = new TestAppHarness();
        var admin = User.Create("admin-dup@souqcore.dev", "Admin", "HASH::Admin123!", UserRole.Admin, harness.Clock.UtcNow);
        await harness.Store.AddAsync(admin);

        var buyer = await harness.Dispatcher.SendCommandAsync(
            new RegisterCustomerCommand("buyer-dup@souqcore.dev", "Buyer Dup", "Buyer123!"));
        var vendor = await harness.Dispatcher.SendCommandAsync(
            new RegisterVendorCommand("v-dup@souqcore.dev", "Dup Owner", "Vendor123!", "shop-dup", "Dup Shop", "متجر مكرر", "EN", "AR"));

        harness.ActAs(admin.Id, UserRole.Admin);
        await harness.Dispatcher.SendCommandAsync(new ReviewVendorStatusCommand(vendor.User.VendorStoreId!.Value, Approve: true));

        harness.ActAs(vendor.User.Id, UserRole.Vendor, vendor.User.VendorStoreId);
        var product = await harness.Dispatcher.SendCommandAsync(
            new CreateProductCommand("DUP-01", "Dripper", "مقطر", "Coffee", "EN", "AR", 100m, "USD", "d.jpg", 5, 1));

        // 1) Customer creates checkout; fire TWO concurrent Stripe webhooks with DIFFERENT EventIds at the exact same time
        harness.ActAs(buyer.User.Id, UserRole.Customer);
        var checkout = await harness.Dispatcher.SendCommandAsync(
            new CreateCheckoutCommand("Cairo", "Maadi", "idem-dup-race-1", [new CheckoutLineRequest(product.Id, 2)]));

        var hookA = JsonSerializer.Serialize(new
        {
            id = "evt_concurrent_A",
            type = "payment_intent.succeeded",
            paymentIntentId = checkout.Order.StripePaymentIntentId
        });
        var hookB = JsonSerializer.Serialize(new
        {
            id = "evt_concurrent_B",
            type = "payment_intent.succeeded",
            paymentIntentId = checkout.Order.StripePaymentIntentId
        });

        var concurrentResults = await Task.WhenAll(
            Task.Run(() => harness.Dispatcher.SendCommandAsync(new ProcessStripeWebhookCommand(hookA, "sig"))),
            Task.Run(() => harness.Dispatcher.SendCommandAsync(new ProcessStripeWebhookCommand(hookB, "sig"))));

        // Exactly ONE settled the order, the other returned AlreadyProcessed=true cleanly!
        Assert.Equal(1, concurrentResults.Count(r => !r.AlreadyProcessed));
        Assert.Equal(1, concurrentResults.Count(r => r.AlreadyProcessed));
        Assert.Equal(2, (await ((ILedgerRepository)harness.Store).ListAllAsync()).Count);
        Assert.Equal(3, (await harness.Store.GetByProductIdAsync(product.Id))!.AvailableQuantity);

        // 2) Advance order to Shipped and START the 2-stage refund approval flow (RefundRequestStatus = PendingApproval)
        var subId = checkout.Order.VendorOrders.Single().Id;
        harness.ActAs(vendor.User.Id, UserRole.Vendor, vendor.User.VendorStoreId);
        await harness.Dispatcher.SendCommandAsync(new AdvanceVendorOrderStatusCommand(subId, VendorOrderStatus.Processing));
        await harness.Dispatcher.SendCommandAsync(new AdvanceVendorOrderStatusCommand(subId, VendorOrderStatus.Shipped, "TRK-DUP-1"));

        harness.ActAs(buyer.User.Id, UserRole.Customer);
        var pendingOrder = await harness.Dispatcher.SendCommandAsync(new RequestVendorOrderRefundCommand(subId, "Arrived damaged"));
        Assert.Equal(RefundRequestStatus.PendingApproval, pendingOrder.VendorOrders.Single().RefundRequestStatus);
        Assert.Equal(MasterOrderStatus.Paid, pendingOrder.Status);

        // Payment webhook arriving AGAIN (new EventId) while refund approval is PendingApproval must be ignored without touching state or ledger
        var hookMidRefund = JsonSerializer.Serialize(new
        {
            id = "evt_during_pending_refund",
            type = "payment_intent.succeeded",
            paymentIntentId = checkout.Order.StripePaymentIntentId
        });
        var midRefundRes = await harness.Dispatcher.SendCommandAsync(new ProcessStripeWebhookCommand(hookMidRefund, "sig"));
        Assert.True(midRefundRes.AlreadyProcessed);
        Assert.False(midRefundRes.LatePaymentRefundTriggered);
        Assert.Equal(0, harness.Stripe.RefundCallCount);

        var persistedDuringPending = await ((IOrderRepository)harness.Store).GetByIdAsync(checkout.Order.Id);
        Assert.Equal(RefundRequestStatus.PendingApproval, persistedDuringPending!.VendorOrders.Single().RefundRequestStatus);
        Assert.Equal(2, (await ((ILedgerRepository)harness.Store).ListAllAsync()).Count);

        // 3) Vendor approves refund -> MasterOrder transitions to Refunded; another late webhook (new EventId) is still ignored safely
        harness.ActAs(vendor.User.Id, UserRole.Vendor, vendor.User.VendorStoreId);
        var refunded = await harness.Dispatcher.SendCommandAsync(new ReviewVendorOrderRefundCommand(subId, Approve: true, "Approved"));
        Assert.Equal(MasterOrderStatus.Refunded, refunded.Status);
        Assert.Equal(1, harness.Stripe.RefundCallCount);

        var hookAfterRefund = JsonSerializer.Serialize(new
        {
            id = "evt_after_refund_completed",
            type = "payment_intent.succeeded",
            paymentIntentId = checkout.Order.StripePaymentIntentId
        });
        var afterRefundRes = await harness.Dispatcher.SendCommandAsync(new ProcessStripeWebhookCommand(hookAfterRefund, "sig"));
        Assert.True(afterRefundRes.AlreadyProcessed);
        Assert.False(afterRefundRes.LatePaymentRefundTriggered);
        Assert.Equal(1, harness.Stripe.RefundCallCount);

        var allEntries = await ((ILedgerRepository)harness.Store).ListAllAsync();
        Assert.Equal(4, allEntries.Count);
        Assert.Equal(0m, allEntries.Sum(e => e.SignedAmount));
    }

    [Fact]
    public async Task Late_Webhook_With_Different_EventId_After_Cancelled_AutoRefund_Does_Not_Refund_Twice()
    {
        using var harness = new TestAppHarness();
        harness.Paymob.IsConfigured = true;

        var admin = User.Create("admin-lr@souqcore.dev", "Admin", "HASH::Admin123!", UserRole.Admin, harness.Clock.UtcNow);
        await harness.Store.AddAsync(admin);

        var buyer = await harness.Dispatcher.SendCommandAsync(
            new RegisterCustomerCommand("buyer-lr@souqcore.dev", "Buyer LR", "Buyer123!"));
        var vendor = await harness.Dispatcher.SendCommandAsync(
            new RegisterVendorCommand("v-lr@souqcore.dev", "LR Owner", "Vendor123!", "shop-lr", "LR Shop", "متجر متأخر", "EN", "AR"));

        harness.ActAs(admin.Id, UserRole.Admin);
        await harness.Dispatcher.SendCommandAsync(new ReviewVendorStatusCommand(vendor.User.VendorStoreId!.Value, Approve: true));

        harness.ActAs(vendor.User.Id, UserRole.Vendor, vendor.User.VendorStoreId);
        var product = await harness.Dispatcher.SendCommandAsync(
            new CreateProductCommand("LR-01", "Scale", "ميزان", "Coffee", "EN", "AR", 75m, "USD", "s.jpg", 3, 1));

        harness.ActAs(buyer.User.Id, UserRole.Customer);
        var checkout = await harness.Dispatcher.SendCommandAsync(
            new CreateCheckoutCommand("Cairo", "Giza", "idem-lr-1", [new CheckoutLineRequest(product.Id, 2)], PaymentProvider: "Paymob"));
        var paymobOrderId = long.Parse(checkout.Order.StripePaymentIntentId!["paymob:".Length..]);

        harness.Clock.UtcNow = harness.Clock.UtcNow.AddMinutes(16);
        await harness.Dispatcher.SendCommandAsync(new ReleaseExpiredReservationsCommand());

        var hook1 = JsonSerializer.Serialize(new
        {
            eventId = "pm_evt_late_first",
            paymobOrderId,
            merchantOrderReference = checkout.Order.OrderNumber,
            transactionId = "880011",
            success = true,
            pending = false,
            amountCents = 750000L,
            currency = "EGP"
        });
        var hook2DifferentEventId = JsonSerializer.Serialize(new
        {
            eventId = "pm_evt_late_second_different_id",
            paymobOrderId,
            merchantOrderReference = checkout.Order.OrderNumber,
            transactionId = "880012",
            success = true,
            pending = false,
            amountCents = 750000L,
            currency = "EGP"
        });

        var first = await harness.Dispatcher.SendCommandAsync(new ProcessPaymobWebhookCommand(hook1, "hmac_ok"));
        Assert.False(first.AlreadyProcessed);
        Assert.True(first.LatePaymentRefundTriggered);
        Assert.Equal(1, harness.Paymob.RefundCallCount);

        // Even with a completely different EventId & TransactionId for the same cancelled order, do NOT double-refund!
        var second = await harness.Dispatcher.SendCommandAsync(new ProcessPaymobWebhookCommand(hook2DifferentEventId, "hmac_ok"));
        Assert.True(second.AlreadyProcessed);
        Assert.False(second.LatePaymentRefundTriggered);
        Assert.Equal(1, harness.Paymob.RefundCallCount);

        var ledgerEntries = await ((ILedgerRepository)harness.Store).ListAllAsync();
        Assert.Equal(4, ledgerEntries.Count);
        Assert.Equal(0m, ledgerEntries.Sum(e => e.SignedAmount));
    }
}

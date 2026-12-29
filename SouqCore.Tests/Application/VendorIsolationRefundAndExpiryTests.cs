using System.Text.Json;
using SouqCore.Application.Features.Admin;
using SouqCore.Application.Features.Auth;
using SouqCore.Application.Features.Orders;
using SouqCore.Application.Features.VendorStudio;
using SouqCore.Domain.Common;
using SouqCore.Domain.Entities;
using SouqCore.Domain.Enums;

namespace SouqCore.Tests.Application;

public class VendorIsolationRefundAndExpiryTests
{
    [Fact]
    public async Task Vendor_Isolation_Refund_Ledger_Reversal_And_15Min_Expiry_Work_EndToEnd()
    {
        using var harness = new TestAppHarness();
        var admin = User.Create("admin@souqcore.dev", "Admin", "HASH::Admin123!", UserRole.Admin, harness.Clock.UtcNow);
        await harness.Store.AddAsync(admin);

        var buyer = await harness.Dispatcher.SendCommandAsync(
            new RegisterCustomerCommand("buyer@souqcore.dev", "Buyer", "Buyer123!"));
        var v1 = await harness.Dispatcher.SendCommandAsync(
            new RegisterVendorCommand("v1@souqcore.dev", "V1", "Vendor123!", "v1-store", "V1", "متجر 1", "EN", "AR"));
        var v2 = await harness.Dispatcher.SendCommandAsync(
            new RegisterVendorCommand("v2@souqcore.dev", "V2", "Vendor123!", "v2-store", "V2", "متجر 2", "EN", "AR"));

        harness.ActAs(admin.Id, UserRole.Admin);
        await harness.Dispatcher.SendCommandAsync(new ReviewVendorStatusCommand(v1.User.VendorStoreId!.Value, Approve: true));
        await harness.Dispatcher.SendCommandAsync(new ReviewVendorStatusCommand(v2.User.VendorStoreId!.Value, Approve: true));

        harness.ActAs(v1.User.Id, UserRole.Vendor, v1.User.VendorStoreId);
        var p1 = await harness.Dispatcher.SendCommandAsync(
            new CreateProductCommand("SKU-01", "Item 1", "منتج 1", "Tech", "EN", "AR", 100m, "USD", "1.jpg", 2, 1));

        harness.ActAs(v2.User.Id, UserRole.Vendor, v2.User.VendorStoreId);
        var p2 = await harness.Dispatcher.SendCommandAsync(
            new CreateProductCommand("SKU-02", "Item 2", "منتج 2", "Tech", "EN", "AR", 200m, "USD", "2.jpg", 1, 1));

        // Vendor 2 cannot edit Vendor 1's product
        var prodIsoEx = await Assert.ThrowsAsync<DomainRuleViolationException>(() =>
            harness.Dispatcher.SendCommandAsync(new UpdateProductStockCommand(p1.Id, 999m, 99)));
        Assert.Equal("PRODUCT_OWNERSHIP_DENIED", prodIsoEx.Code);

        // 1) Test 15-minute expiration releasing unpaid reservation back to stock
        harness.ActAs(buyer.User.Id, UserRole.Customer);
        var unpaidCheckout = await harness.Dispatcher.SendCommandAsync(
            new CreateCheckoutCommand("Cairo", "Street 1", "idem-unpaid-1", [new CheckoutLineRequest(p2.Id, 1)]));
        Assert.Equal(MasterOrderStatus.Reserved, unpaidCheckout.Order.Status);

        harness.Clock.UtcNow = harness.Clock.UtcNow.AddMinutes(16);
        var released = await harness.Dispatcher.SendCommandAsync(new ReleaseExpiredReservationsCommand());
        Assert.Equal(1, released);

        var invAfterExpiry = await harness.Store.GetByProductIdAsync(p2.Id);
        Assert.Equal(1, invAfterExpiry!.AvailableQuantity);
        Assert.Equal(0, invAfterExpiry.ReservedQuantity);

        // 2) Now checkout both products, pay, ship V1, and refund V2
        var paidCheckout = await harness.Dispatcher.SendCommandAsync(
            new CreateCheckoutCommand(
                "Cairo",
                "Street 2",
                "idem-paid-2",
                [new CheckoutLineRequest(p1.Id, 1), new CheckoutLineRequest(p2.Id, 1)]));

        var webhookPayload = JsonSerializer.Serialize(new
        {
            id = "evt_paid_2",
            type = "payment_intent.succeeded",
            paymentIntentId = paidCheckout.Order.StripePaymentIntentId
        });
        await harness.Dispatcher.SendCommandAsync(new ProcessStripeWebhookCommand(webhookPayload, "sig"));

        var sub1 = paidCheckout.Order.VendorOrders.Single(v => v.VendorStoreId == v1.User.VendorStoreId);
        var sub2 = paidCheckout.Order.VendorOrders.Single(v => v.VendorStoreId == v2.User.VendorStoreId);

        // Vendor 2 cannot advance Vendor 1's sub-order
        harness.ActAs(v2.User.Id, UserRole.Vendor, v2.User.VendorStoreId);
        var orderIsoEx = await Assert.ThrowsAsync<DomainRuleViolationException>(() =>
            harness.Dispatcher.SendCommandAsync(new AdvanceVendorOrderStatusCommand(sub1.Id, VendorOrderStatus.Processing)));
        Assert.Equal("VENDOR_OWNERSHIP_DENIED", orderIsoEx.Code);

        // Vendor 1 ships and delivers sub1
        harness.ActAs(v1.User.Id, UserRole.Vendor, v1.User.VendorStoreId);
        await harness.Dispatcher.SendCommandAsync(new AdvanceVendorOrderStatusCommand(sub1.Id, VendorOrderStatus.Processing));
        await harness.Dispatcher.SendCommandAsync(new AdvanceVendorOrderStatusCommand(sub1.Id, VendorOrderStatus.Shipped, "TRK-77"));
        await harness.Dispatcher.SendCommandAsync(new AdvanceVendorOrderStatusCommand(sub1.Id, VendorOrderStatus.Delivered));

        // Customer refunds sub2 -> Ledger reverses Vendor 2 back to 0.00 while Vendor 1 keeps $90.00
        harness.ActAs(buyer.User.Id, UserRole.Customer);
        var afterRefund = await harness.Dispatcher.SendCommandAsync(new RequestVendorOrderRefundCommand(sub2.Id));
        Assert.Equal(MasterOrderStatus.Completed, afterRefund.Status);

        harness.ActAs(v2.User.Id, UserRole.Vendor, v2.User.VendorStoreId);
        var v2Dash = await harness.Dispatcher.SendQueryAsync(new GetVendorDashboardQuery());
        Assert.Equal(0m, v2Dash.NetBalance);
        Assert.Equal(180m, v2Dash.TotalRefunds);

        harness.ActAs(admin.Id, UserRole.Admin);
        var adminDash = await harness.Dispatcher.SendQueryAsync(new GetAdminDashboardQuery());
        Assert.Equal(10m, adminDash.NetPlatformCommission); // Only 10% of Vendor 1 ($100) remains
    }
}

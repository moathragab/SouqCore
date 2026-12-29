using SouqCore.Domain.Common;
using SouqCore.Domain.Entities;
using SouqCore.Domain.Enums;
using SouqCore.Domain.Events;
using SouqCore.Domain.ValueObjects;

namespace SouqCore.Tests.Domain;

public class MultiVendorOrderAndStateMachineTests
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 28, 14, 0, 0, TimeSpan.Zero);

    private static (VendorStore Vendor, Product Product) CreateVendorWithProduct(
        string slug,
        string sku,
        decimal price,
        string currency = "USD",
        bool approved = true)
    {
        var owner = User.Create($"{slug}@souqcore.dev", $"{slug} Owner", "hashed-pw", UserRole.Vendor, BaseTime);
        var vendor = VendorStore.Create(
            owner.Id,
            Slug.Of(slug),
            $"{slug} Store",
            $"متجر {slug}",
            "Desc EN",
            "وصف عربي",
            BaseTime,
            autoApprove: approved);

        var product = Product.Create(
            vendor.Id,
            SkuCode.Of(sku),
            $"Product {sku}",
            $"منتج {sku}",
            "Audio",
            "Spec EN",
            "مواصفات",
            Money.Of(price, currency),
            "img.jpg",
            BaseTime);

        return (vendor, product);
    }

    [Fact]
    public void CreateReserved_Splits_Cart_Into_Independent_Vendor_SubOrders_With_90_10_Split()
    {
        var (v1, p1) = CreateVendorWithProduct("nord-audio", "AURA-01", 240.00m);
        var (v2, p2) = CreateVendorWithProduct("kinetik-lab", "K65-DECK", 160.00m);
        var customerId = Guid.NewGuid();

        var order = MasterOrder.CreateReserved(
            "SC-2026-0001",
            customerId,
            "Cairo",
            "15 Zamalek St",
            "idem-key-1",
            [
                new CheckoutLineInput(v1, p1, 1),
                new CheckoutLineInput(v2, p2, 2)
            ],
            BaseTime);

        Assert.Equal(MasterOrderStatus.Reserved, order.Status);
        Assert.Equal(560.00m, order.TotalAmount.Amount);
        Assert.Equal(2, order.VendorOrders.Count);

        var sub1 = order.VendorOrders.Single(v => v.VendorStoreId == v1.Id);
        Assert.Equal("SC-2026-0001-V1", sub1.SubOrderNumber);
        Assert.Equal(240.00m, sub1.SubtotalAmount.Amount);
        Assert.Equal(24.00m, sub1.PlatformFeeAmount.Amount);
        Assert.Equal(216.00m, sub1.VendorNetAmount.Amount);

        var sub2 = order.VendorOrders.Single(v => v.VendorStoreId == v2.Id);
        Assert.Equal("SC-2026-0001-V2", sub2.SubOrderNumber);
        Assert.Equal(320.00m, sub2.SubtotalAmount.Amount);
        Assert.Equal(32.00m, sub2.PlatformFeeAmount.Amount);
        Assert.Equal(288.00m, sub2.VendorNetAmount.Amount);

        Assert.Contains(order.DomainEvents, e => e is OrderReservedDomainEvent);
    }

    [Fact]
    public void CreateReserved_Rejects_Unapproved_Vendor_And_Mixed_Currencies()
    {
        var (pendingVendor, p1) = CreateVendorWithProduct("pending-shop", "PEND-01", 50m, approved: false);

        var ex = Assert.Throws<DomainRuleViolationException>(() =>
            MasterOrder.CreateReserved(
                "SC-2026-0002",
                Guid.NewGuid(),
                "Mansoura",
                "Al-Gomhoria St",
                "idem-key-2",
                [new CheckoutLineInput(pendingVendor, p1, 1)],
                BaseTime));
        Assert.Equal("VENDOR_NOT_APPROVED", ex.Code);

        var (usdVendor, usdProd) = CreateVendorWithProduct("usd-shop", "USD-01", 50m, "USD");
        var (egpVendor, egpProd) = CreateVendorWithProduct("egp-shop", "EGP-01", 500m, "EGP");

        var currEx = Assert.Throws<DomainRuleViolationException>(() =>
            MasterOrder.CreateReserved(
                "SC-2026-0003",
                Guid.NewGuid(),
                "Cairo",
                "Maadi",
                "idem-key-3",
                [
                    new CheckoutLineInput(usdVendor, usdProd, 1),
                    new CheckoutLineInput(egpVendor, egpProd, 1)
                ],
                BaseTime));
        Assert.Equal("CURRENCY_MISMATCH", currEx.Code);
    }

    [Fact]
    public void Vendor_Isolation_And_State_Machine_Transitions_Are_Strictly_Enforced()
    {
        var (v1, p1) = CreateVendorWithProduct("studio-a", "STD-01", 100m);
        var (v2, p2) = CreateVendorWithProduct("studio-b", "STD-02", 200m);

        var order = MasterOrder.CreateReserved(
            "SC-2026-0004",
            Guid.NewGuid(),
            "Alexandria",
            "Corniche Rd",
            "idem-key-4",
            [
                new CheckoutLineInput(v1, p1, 1),
                new CheckoutLineInput(v2, p2, 1)
            ],
            BaseTime);

        var sub1 = order.VendorOrders.Single(v => v.VendorStoreId == v1.Id);
        var sub2 = order.VendorOrders.Single(v => v.VendorStoreId == v2.Id);

        // Cannot skip from Reserved to Shipped
        Assert.Throws<InvalidStateTransitionException>(() =>
            order.AdvanceVendorOrderStatus(sub1.Id, v1.Id, VendorOrderStatus.Shipped, "TRK-1", BaseTime));

        order.MarkPaid("pi_test_123", BaseTime.AddMinutes(1));
        Assert.Equal(MasterOrderStatus.Paid, order.Status);

        // Cannot cancel after payment
        Assert.Throws<InvalidStateTransitionException>(() => order.Cancel(BaseTime.AddMinutes(2)));

        // Cross-vendor isolation: Vendor 2 cannot modify Vendor 1's sub-order
        var authEx = Assert.Throws<DomainRuleViolationException>(() =>
            order.AdvanceVendorOrderStatus(sub1.Id, v2.Id, VendorOrderStatus.Processing, null, BaseTime.AddMinutes(3)));
        Assert.Equal("VENDOR_OWNERSHIP_DENIED", authEx.Code);

        // Valid full fulfillment flow for both sub-orders -> MasterOrder becomes Completed
        order.AdvanceVendorOrderStatus(sub1.Id, v1.Id, VendorOrderStatus.Processing, null, BaseTime.AddMinutes(4));
        order.AdvanceVendorOrderStatus(sub1.Id, v1.Id, VendorOrderStatus.Shipped, "ARAMEX-101", BaseTime.AddMinutes(5));
        order.AdvanceVendorOrderStatus(sub1.Id, v1.Id, VendorOrderStatus.Delivered, null, BaseTime.AddMinutes(6));
        Assert.Equal(MasterOrderStatus.Paid, order.Status); // Sub2 still Paid

        order.AdvanceVendorOrderStatus(sub2.Id, v2.Id, VendorOrderStatus.Processing, null, BaseTime.AddMinutes(7));
        order.AdvanceVendorOrderStatus(sub2.Id, v2.Id, VendorOrderStatus.Shipped, "DHL-202", BaseTime.AddMinutes(8));
        order.AdvanceVendorOrderStatus(sub2.Id, v2.Id, VendorOrderStatus.Delivered, null, BaseTime.AddMinutes(9));

        Assert.Equal("ARAMEX-101", sub1.TrackingCode);
        Assert.Equal(MasterOrderStatus.Completed, order.Status);
    }
}

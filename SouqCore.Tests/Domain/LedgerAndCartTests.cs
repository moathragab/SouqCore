using SouqCore.Domain.Common;
using SouqCore.Domain.Entities;
using SouqCore.Domain.Enums;
using SouqCore.Domain.ValueObjects;

namespace SouqCore.Tests.Domain;

public class LedgerAndCartTests
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 28, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Ledger_Sale_And_Refund_Reversal_Balance_Exactly_To_Zero()
    {
        var vendorOwner = User.Create("v@souqcore.dev", "Vendor", "hash", UserRole.Vendor, BaseTime);
        var vendor = VendorStore.Create(
            vendorOwner.Id,
            Slug.Of("atelier-one"),
            "Atelier One",
            "اتيليه ون",
            "EN",
            "AR",
            BaseTime,
            commissionRate: 0.10m,
            autoApprove: true);

        var product = Product.Create(
            vendor.Id,
            SkuCode.Of("SOLIS-03"),
            "SOLIS Lamp",
            "مصباح سوليس",
            "Lighting",
            "EN",
            "AR",
            Money.Of(155.00m),
            "lamp.jpg",
            BaseTime);

        var order = MasterOrder.CreateReserved(
            "SC-2026-0099",
            Guid.NewGuid(),
            "Cairo",
            "New Cairo",
            "idem-99",
            [new CheckoutLineInput(vendor, product, 1)],
            BaseTime);

        var subOrder = order.VendorOrders.Single();

        // Must fail before Paid
        Assert.Throws<DomainRuleViolationException>(() =>
            LedgerEntry.CreateSaleEntries(subOrder, "pi_1", BaseTime));

        order.MarkPaid("pi_1", BaseTime.AddMinutes(1));
        var saleEntries = LedgerEntry.CreateSaleEntries(subOrder, "pi_1", BaseTime.AddMinutes(1));

        Assert.Equal(2, saleEntries.Count);
        Assert.Equal(139.50m, saleEntries.Single(e => e.EntryType == LedgerEntryType.SaleCredit).SignedAmount);
        Assert.Equal(15.50m, saleEntries.Single(e => e.EntryType == LedgerEntryType.PlatformFee).SignedAmount);

        order.RefundVendorOrder(subOrder.Id, BaseTime.AddMinutes(10));
        var refundEntries = LedgerEntry.CreateRefundReversalEntries(subOrder, "re_1", BaseTime.AddMinutes(10));

        var allEntries = saleEntries.Concat(refundEntries).ToList();
        var vendorNetBalance = allEntries
            .Where(e => e.EntryType is LedgerEntryType.SaleCredit or LedgerEntryType.RefundReversal)
            .Sum(e => e.SignedAmount);
        var platformNetBalance = allEntries
            .Where(e => e.EntryType is LedgerEntryType.PlatformFee or LedgerEntryType.PlatformFeeReversal)
            .Sum(e => e.SignedAmount);

        Assert.Equal(MasterOrderStatus.Refunded, order.Status);
        Assert.Equal(0m, vendorNetBalance);
        Assert.Equal(0m, platformNetBalance);
    }

    [Fact]
    public void Ledger_Late_Payment_AutoRefund_Creates_Balanced_Capture_And_Reversal_Entries()
    {
        var vendorOwner = User.Create("v2@souqcore.dev", "Vendor Two", "hash", UserRole.Vendor, BaseTime);
        var vendor = VendorStore.Create(
            vendorOwner.Id,
            Slug.Of("atelier-two"),
            "Atelier Two",
            "اتيليه تو",
            "EN",
            "AR",
            BaseTime,
            commissionRate: 0.10m,
            autoApprove: true);

        var product = Product.Create(
            vendor.Id,
            SkuCode.Of("SOLIS-04"),
            "SOLIS Kettle",
            "إبريق سوليس",
            "Coffee",
            "EN",
            "AR",
            Money.Of(155.00m),
            "kettle.jpg",
            BaseTime);

        var order = MasterOrder.CreateReserved(
            "SC-2026-0100",
            Guid.NewGuid(),
            "Cairo",
            "Maadi",
            "idem-100",
            [new CheckoutLineInput(vendor, product, 1)],
            BaseTime);

        var subOrder = order.VendorOrders.Single();

        // Must fail while still Reserved
        var statusEx = Assert.Throws<DomainRuleViolationException>(() =>
            LedgerEntry.CreateLatePaymentAutoRefundEntries(subOrder, "paymob_txn_9911", "re_paymob_5544", BaseTime.AddMinutes(16)));
        Assert.Equal("LEDGER_SUBORDER_NOT_CANCELLED", statusEx.Code);

        order.Cancel(BaseTime.AddMinutes(15));

        // Must reject blank capture or refund reference
        Assert.Throws<DomainRuleViolationException>(() =>
            LedgerEntry.CreateLatePaymentAutoRefundEntries(subOrder, " ", "re_paymob_5544", BaseTime.AddMinutes(16)));
        Assert.Throws<DomainRuleViolationException>(() =>
            LedgerEntry.CreateLatePaymentAutoRefundEntries(subOrder, "paymob_txn_9911", "", BaseTime.AddMinutes(16)));

        var entries = LedgerEntry.CreateLatePaymentAutoRefundEntries(
            subOrder,
            "paymob_txn_9911",
            "re_paymob_5544",
            BaseTime.AddMinutes(16));

        Assert.Equal(4, entries.Count);

        var saleCredit = entries.Single(e => e.EntryType == LedgerEntryType.SaleCredit);
        var platformFee = entries.Single(e => e.EntryType == LedgerEntryType.PlatformFee);
        var refundReversal = entries.Single(e => e.EntryType == LedgerEntryType.RefundReversal);
        var feeReversal = entries.Single(e => e.EntryType == LedgerEntryType.PlatformFeeReversal);

        Assert.Equal(139.50m, saleCredit.SignedAmount);
        Assert.Equal("paymob_txn_9911", saleCredit.ReferenceId);
        Assert.Equal(15.50m, platformFee.SignedAmount);
        Assert.Equal("paymob_txn_9911", platformFee.ReferenceId);

        Assert.Equal(-139.50m, refundReversal.SignedAmount);
        Assert.Equal("re_paymob_5544", refundReversal.ReferenceId);
        Assert.Equal(-15.50m, feeReversal.SignedAmount);
        Assert.Equal("re_paymob_5544", feeReversal.ReferenceId);

        Assert.Equal(0m, entries.Sum(e => e.SignedAmount));
        Assert.Equal(0m, saleCredit.SignedAmount + refundReversal.SignedAmount);
        Assert.Equal(0m, platformFee.SignedAmount + feeReversal.SignedAmount);
    }

    [Fact]
    public void Cart_Merges_Duplicate_Items_And_Enforces_Line_Limit()
    {
        var cart = Cart.Create(Guid.NewGuid(), BaseTime);
        var productId = Guid.NewGuid();
        var vendorId = Guid.NewGuid();

        cart.AddItem(productId, vendorId, 2, BaseTime);
        cart.AddItem(productId, vendorId, 3, BaseTime.AddSeconds(10));

        Assert.Single(cart.Items);
        Assert.Equal(5, cart.Items.Single().Quantity);

        var maxEx = Assert.Throws<DomainRuleViolationException>(() =>
            cart.AddItem(productId, vendorId, 46, BaseTime.AddSeconds(20)));
        Assert.Equal("CART_MAX_QTY_EXCEEDED", maxEx.Code);

        cart.UpdateItemQuantity(productId, 0, BaseTime.AddSeconds(30));
        Assert.Empty(cart.Items);
    }

    [Fact]
    public void IdempotencyRecord_Rejects_Different_Payload_Hash_For_Same_Key()
    {
        var record = IdempotencyRecord.Create("idem-abc", "hash-v1", 200, "{}", BaseTime);
        record.EnsureMatchesRequestHash("hash-v1");

        var ex = Assert.Throws<DomainRuleViolationException>(() =>
            record.EnsureMatchesRequestHash("hash-different"));
        Assert.Equal("IDEMPOTENCY_PAYLOAD_MISMATCH", ex.Code);
    }
}

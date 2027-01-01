using SouqCore.Domain.Common;
using SouqCore.Domain.Enums;

namespace SouqCore.Domain.Entities;

/// <summary>
/// Immutable append-only double-entry financial ledger record. Entries are never updated or deleted.
/// </summary>
public sealed class LedgerEntry : Entity
{
    public Guid MasterOrderId { get; private set; }
    public Guid VendorOrderId { get; private set; }
    public Guid VendorStoreId { get; private set; }
    public LedgerEntryType EntryType { get; private set; }
    public decimal SignedAmount { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public string ReferenceId { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }

    private LedgerEntry() { }

    private LedgerEntry(
        Guid masterOrderId,
        Guid vendorOrderId,
        Guid vendorStoreId,
        LedgerEntryType entryType,
        decimal signedAmount,
        string currency,
        string referenceId,
        DateTimeOffset createdAtUtc)
    {
        Id = Guid.NewGuid();
        MasterOrderId = masterOrderId;
        VendorOrderId = vendorOrderId;
        VendorStoreId = vendorStoreId;
        EntryType = entryType;
        SignedAmount = signedAmount;
        Currency = currency;
        ReferenceId = referenceId;
        CreatedAtUtc = createdAtUtc;
    }

    /// <summary>
    /// Creates immutable sale credit (90% vendor net) and platform fee (10%) entries for a paid sub-order.
    /// </summary>
    public static IReadOnlyList<LedgerEntry> CreateSaleEntries(
        VendorOrder vendorOrder,
        string paymentReferenceId,
        DateTimeOffset utcNow)
    {
        ArgumentNullException.ThrowIfNull(vendorOrder);
        ValidateReference(paymentReferenceId);

        if (vendorOrder.Status != VendorOrderStatus.Paid)
        {
            throw new DomainRuleViolationException(
                "LEDGER_SUBORDER_NOT_PAID",
                $"Cannot record sale ledger entries for sub-order '{vendorOrder.SubOrderNumber}' in status '{vendorOrder.Status}'.");
        }

        return
        [
            new LedgerEntry(
                vendorOrder.MasterOrderId,
                vendorOrder.Id,
                vendorOrder.VendorStoreId,
                LedgerEntryType.SaleCredit,
                vendorOrder.VendorNetAmount.Amount,
                vendorOrder.VendorNetAmount.Currency,
                paymentReferenceId.Trim(),
                utcNow),
            new LedgerEntry(
                vendorOrder.MasterOrderId,
                vendorOrder.Id,
                vendorOrder.VendorStoreId,
                LedgerEntryType.PlatformFee,
                vendorOrder.PlatformFeeAmount.Amount,
                vendorOrder.PlatformFeeAmount.Currency,
                paymentReferenceId.Trim(),
                utcNow)
        ];
    }

    /// <summary>
    /// Creates append-only negative reversal entries for both vendor net and platform fee when refunded.
    /// </summary>
    public static IReadOnlyList<LedgerEntry> CreateRefundReversalEntries(
        VendorOrder vendorOrder,
        string refundReferenceId,
        DateTimeOffset utcNow)
    {
        ArgumentNullException.ThrowIfNull(vendorOrder);
        ValidateReference(refundReferenceId);

        if (vendorOrder.Status != VendorOrderStatus.Refunded)
        {
            throw new DomainRuleViolationException(
                "LEDGER_SUBORDER_NOT_REFUNDED",
                $"Cannot record refund reversal for sub-order '{vendorOrder.SubOrderNumber}' in status '{vendorOrder.Status}'.");
        }

        return
        [
            new LedgerEntry(
                vendorOrder.MasterOrderId,
                vendorOrder.Id,
                vendorOrder.VendorStoreId,
                LedgerEntryType.RefundReversal,
                -vendorOrder.VendorNetAmount.Amount,
                vendorOrder.VendorNetAmount.Currency,
                refundReferenceId.Trim(),
                utcNow),
            new LedgerEntry(
                vendorOrder.MasterOrderId,
                vendorOrder.Id,
                vendorOrder.VendorStoreId,
                LedgerEntryType.PlatformFeeReversal,
                -vendorOrder.PlatformFeeAmount.Amount,
                vendorOrder.PlatformFeeAmount.Currency,
                refundReferenceId.Trim(),
                utcNow)
        ];
    }

    /// <summary>
    /// Creates balanced capture (+SaleCredit, +PlatformFee) and automatic refund reversal (-RefundReversal, -PlatformFeeReversal)
    /// entries when a late payment arrives for an already-cancelled order and is immediately refunded at the gateway.
    /// Keeps the ledger 100% reconcilable with external gateway statements while netting vendor and platform balances to zero.
    /// </summary>
    public static IReadOnlyList<LedgerEntry> CreateLatePaymentAutoRefundEntries(
        VendorOrder vendorOrder,
        string paymentReferenceId,
        string refundReferenceId,
        DateTimeOffset utcNow)
    {
        ArgumentNullException.ThrowIfNull(vendorOrder);
        ValidateReference(paymentReferenceId);
        ValidateReference(refundReferenceId);

        if (vendorOrder.Status != VendorOrderStatus.Cancelled)
        {
            throw new DomainRuleViolationException(
                "LEDGER_SUBORDER_NOT_CANCELLED",
                $"Cannot record late-payment auto-refund entries for sub-order '{vendorOrder.SubOrderNumber}' in status '{vendorOrder.Status}'.");
        }

        var cleanPaymentRef = paymentReferenceId.Trim();
        var cleanRefundRef = refundReferenceId.Trim();

        return
        [
            new LedgerEntry(
                vendorOrder.MasterOrderId,
                vendorOrder.Id,
                vendorOrder.VendorStoreId,
                LedgerEntryType.SaleCredit,
                vendorOrder.VendorNetAmount.Amount,
                vendorOrder.VendorNetAmount.Currency,
                cleanPaymentRef,
                utcNow),
            new LedgerEntry(
                vendorOrder.MasterOrderId,
                vendorOrder.Id,
                vendorOrder.VendorStoreId,
                LedgerEntryType.PlatformFee,
                vendorOrder.PlatformFeeAmount.Amount,
                vendorOrder.PlatformFeeAmount.Currency,
                cleanPaymentRef,
                utcNow),
            new LedgerEntry(
                vendorOrder.MasterOrderId,
                vendorOrder.Id,
                vendorOrder.VendorStoreId,
                LedgerEntryType.RefundReversal,
                -vendorOrder.VendorNetAmount.Amount,
                vendorOrder.VendorNetAmount.Currency,
                cleanRefundRef,
                utcNow),
            new LedgerEntry(
                vendorOrder.MasterOrderId,
                vendorOrder.Id,
                vendorOrder.VendorStoreId,
                LedgerEntryType.PlatformFeeReversal,
                -vendorOrder.PlatformFeeAmount.Amount,
                vendorOrder.PlatformFeeAmount.Currency,
                cleanRefundRef,
                utcNow)
        ];
    }

    private static void ValidateReference(string referenceId)
    {
        if (string.IsNullOrWhiteSpace(referenceId))
        {
            throw new DomainRuleViolationException("LEDGER_REF_REQUIRED", "Financial reference ID is required.");
        }
    }
}

using SouqCore.Domain.Common;
using SouqCore.Domain.Enums;
using SouqCore.Domain.Events;
using SouqCore.Domain.ValueObjects;

namespace SouqCore.Domain.Entities;

/// <summary>
/// Input descriptor for creating an atomic multi-vendor checkout split.
/// </summary>
public sealed record CheckoutLineInput(
    VendorStore Vendor,
    Product Product,
    int Quantity);

/// <summary>
/// Master customer order coordinating independent per-vendor sub-orders, inventory holds, and payment lifecycle.
/// </summary>
public sealed class MasterOrder : AggregateRoot
{
    private readonly List<VendorOrder> _vendorOrders = [];

    public string OrderNumber { get; private set; } = string.Empty;
    public Guid CustomerId { get; private set; }
    public MasterOrderStatus Status { get; private set; }
    public Money TotalAmount { get; private set; }
    public decimal DiscountAmount { get; private set; }
    public string? CouponCode { get; private set; }
    public string ShippingCity { get; private set; } = string.Empty;
    public string ShippingAddress { get; private set; } = string.Empty;
    public string? StripePaymentIntentId { get; private set; }
    public string IdempotencyKey { get; private set; } = string.Empty;
    public DateTimeOffset ReservationExpiresAtUtc { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset? PaidAtUtc { get; private set; }

    public IReadOnlyCollection<VendorOrder> VendorOrders => _vendorOrders.AsReadOnly();

    private MasterOrder() { }

    /// <summary>
    /// Creates a reserved master order and splits line items into independent sub-orders per approved vendor.
    /// </summary>
    public static MasterOrder CreateReserved(
        string orderNumber,
        Guid customerId,
        string shippingCity,
        string shippingAddress,
        string idempotencyKey,
        IReadOnlyCollection<CheckoutLineInput> lines,
        DateTimeOffset utcNow,
        TimeSpan? reservationDuration = null,
        string? couponCode = null,
        decimal discountAmount = 0m)
    {
        if (string.IsNullOrWhiteSpace(orderNumber))
            throw new DomainRuleViolationException("ORDER_NUMBER_REQUIRED", "Order number is required.");
        if (customerId == Guid.Empty)
            throw new DomainRuleViolationException("ORDER_CUSTOMER_REQUIRED", "CustomerId is required.");
        if (string.IsNullOrWhiteSpace(shippingCity) || string.IsNullOrWhiteSpace(shippingAddress))
            throw new DomainRuleViolationException("SHIPPING_REQUIRED", "Shipping city and address are required.");
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            throw new DomainRuleViolationException("IDEMPOTENCY_KEY_REQUIRED", "Idempotency key is required.");
        if (lines is null || lines.Count == 0)
            throw new DomainRuleViolationException("ORDER_EMPTY", "Cannot create an order without line items.");

        var holdDuration = reservationDuration ?? InventoryReservation.DefaultHoldDuration;
        if (holdDuration <= TimeSpan.Zero)
            throw new DomainRuleViolationException("RESERVATION_TTL_INVALID", "Hold duration must be positive.");

        var currency = lines.First().Product.Price.Currency;
        var masterId = Guid.NewGuid();
        var trimmedOrderNumber = orderNumber.Trim().ToUpperInvariant();

        var vendorGroups = lines.GroupBy(l => l.Vendor.Id).ToList();
        var vendorOrders = new List<VendorOrder>(vendorGroups.Count);
        var masterTotal = Money.Zero(currency);

        for (var i = 0; i < vendorGroups.Count; i++)
        {
            var group = vendorGroups[i];
            var vendor = group.First().Vendor;
            vendor.EnsureCanSell();

            var orderItems = new List<OrderItem>();
            var vendorSubtotal = Money.Zero(currency);
            var subOrderId = Guid.NewGuid();

            foreach (var line in group)
            {
                if (line.Quantity <= 0)
                {
                    throw new DomainRuleViolationException("QUANTITY_INVALID", "Line quantity must be positive.");
                }

                line.Product.EnsureOwnedBy(vendor.Id);
                line.Product.EnsurePurchasable();

                if (!string.Equals(line.Product.Price.Currency, currency, StringComparison.Ordinal))
                {
                    throw new DomainRuleViolationException(
                        "CURRENCY_MISMATCH",
                        $"Mixed currencies in one checkout are not supported ('{currency}' vs '{line.Product.Price.Currency}').");
                }

                var lineTotal = line.Product.Price.Multiply(line.Quantity);
                vendorSubtotal += lineTotal;

                orderItems.Add(new OrderItem(
                    subOrderId,
                    line.Product.Id,
                    line.Product.Sku.Value,
                    line.Product.NameEn,
                    line.Product.NameAr,
                    line.Quantity,
                    line.Product.Price));
            }

            var (platformFee, vendorNet) = vendorSubtotal.AllocateCommission(vendor.CommissionRate);
            var subOrderNumber = $"{trimmedOrderNumber}-V{i + 1}";

            vendorOrders.Add(new VendorOrder(
                subOrderId,
                subOrderNumber,
                masterId,
                vendor.Id,
                vendorSubtotal,
                platformFee,
                vendorNet,
                orderItems,
                utcNow));

            masterTotal += vendorSubtotal;
        }

        var expiresAt = utcNow.Add(holdDuration);
        var cleanDiscount = discountAmount > 0m ? Math.Min(discountAmount, Math.Max(0m, masterTotal.Amount - 1m)) : 0m;
        var finalTotal = Money.Of(masterTotal.Amount - cleanDiscount, currency);

        var order = new MasterOrder
        {
            Id = masterId,
            OrderNumber = trimmedOrderNumber,
            CustomerId = customerId,
            Status = MasterOrderStatus.Reserved,
            TotalAmount = finalTotal,
            DiscountAmount = cleanDiscount,
            CouponCode = string.IsNullOrWhiteSpace(couponCode) ? null : couponCode.Trim().ToUpperInvariant(),
            ShippingCity = shippingCity.Trim(),
            ShippingAddress = shippingAddress.Trim(),
            IdempotencyKey = idempotencyKey.Trim(),
            ReservationExpiresAtUtc = expiresAt,
            CreatedAtUtc = utcNow
        };
        order._vendorOrders.AddRange(vendorOrders);
        order.RaiseDomainEvent(new OrderReservedDomainEvent(masterId, trimmedOrderNumber, expiresAt, utcNow));
        return order;
    }

    public void AttachPaymentIntent(string paymentIntentId)
    {
        if (string.IsNullOrWhiteSpace(paymentIntentId))
        {
            throw new DomainRuleViolationException("PAYMENT_INTENT_REQUIRED", "Stripe PaymentIntentId is required.");
        }

        StripePaymentIntentId = paymentIntentId.Trim();
    }

    public void MarkPaid(string paymentIntentId, DateTimeOffset utcNow)
    {
        if (Status != MasterOrderStatus.Pending && Status != MasterOrderStatus.Reserved)
        {
            throw new InvalidStateTransitionException(
                "ORDER_INVALID_TRANSITION",
                $"Cannot mark order '{OrderNumber}' as Paid from '{Status}'.");
        }

        AttachPaymentIntent(paymentIntentId);
        Status = MasterOrderStatus.Paid;
        PaidAtUtc = utcNow;

        foreach (var subOrder in _vendorOrders)
        {
            subOrder.TransitionTo(VendorOrderStatus.Paid, null, utcNow);
        }

        RaiseDomainEvent(new OrderPaidDomainEvent(
            Id,
            OrderNumber,
            TotalAmount.Amount,
            TotalAmount.Currency,
            utcNow));
    }

    public void Cancel(DateTimeOffset utcNow)
    {
        if (Status != MasterOrderStatus.Pending && Status != MasterOrderStatus.Reserved)
        {
            throw new InvalidStateTransitionException(
                "ORDER_CANNOT_CANCEL",
                $"Cannot cancel order '{OrderNumber}' once it is '{Status}'.");
        }

        Status = MasterOrderStatus.Cancelled;
        foreach (var subOrder in _vendorOrders)
        {
            subOrder.TransitionTo(VendorOrderStatus.Cancelled, null, utcNow);
        }
    }

    /// <summary>
    /// Advances a vendor's own sub-order through its state machine and synchronizes master order status.
    /// </summary>
    public VendorOrder AdvanceVendorOrderStatus(
        Guid vendorOrderId,
        Guid actingVendorStoreId,
        VendorOrderStatus targetStatus,
        string? trackingCode,
        DateTimeOffset utcNow)
    {
        var subOrder = GetVendorOrder(vendorOrderId);
        subOrder.EnsureOwnedBy(actingVendorStoreId);

        if (targetStatus == VendorOrderStatus.Refunded)
        {
            throw new InvalidStateTransitionException(
                "USE_REFUND_OPERATION",
                "Use RefundVendorOrder to process financial refunds.");
        }

        var previous = subOrder.Status;
        subOrder.TransitionTo(targetStatus, trackingCode, utcNow);
        SyncStatusFromVendorOrders();

        RaiseDomainEvent(new VendorOrderStatusChangedDomainEvent(
            subOrder.Id,
            Id,
            subOrder.VendorStoreId,
            subOrder.SubOrderNumber,
            previous,
            subOrder.Status,
            utcNow));

        return subOrder;
    }

    /// <summary>
    /// Computes the deterministic pro-rata customer payment share for a vendor sub-order,
    /// ensuring partial refunds on coupon-discounted orders never exceed MasterOrder.TotalAmount.
    /// </summary>
    public decimal CalculateRefundableCustomerAmount(Guid vendorOrderId)
    {
        var target = GetVendorOrder(vendorOrderId);
        if (DiscountAmount <= 0m)
        {
            return target.SubtotalAmount.Amount;
        }

        var ordered = _vendorOrders
            .OrderBy(v => v.SubOrderNumber, StringComparer.Ordinal)
            .ToList();
        var grossSum = ordered.Sum(v => v.SubtotalAmount.Amount);
        if (grossSum <= 0m)
        {
            return 0m;
        }

        var allocated = 0m;
        for (var i = 0; i < ordered.Count; i++)
        {
            var current = ordered[i];
            decimal share;
            if (i == ordered.Count - 1)
            {
                share = Math.Max(0m, TotalAmount.Amount - allocated);
            }
            else
            {
                share = Math.Round(
                    TotalAmount.Amount * (current.SubtotalAmount.Amount / grossSum),
                    2,
                    MidpointRounding.AwayFromZero);
                allocated += share;
            }

            if (current.Id == vendorOrderId)
            {
                return share;
            }
        }

        return target.SubtotalAmount.Amount;
    }

    /// <summary>
    /// Refunds a paid/fulfilled vendor sub-order immediately and emits a financial reversal domain event.
    /// </summary>
    public VendorOrder RefundVendorOrder(Guid vendorOrderId, DateTimeOffset utcNow, string? reason = null)
    {
        var subOrder = GetVendorOrder(vendorOrderId);
        var previous = subOrder.Status;
        var refundableCustomerAmount = CalculateRefundableCustomerAmount(vendorOrderId);
        subOrder.TransitionTo(VendorOrderStatus.Refunded, null, utcNow);
        subOrder.MarkImmediateRefund(reason, utcNow);
        SyncStatusFromVendorOrders();

        RaiseDomainEvent(new VendorOrderStatusChangedDomainEvent(
            subOrder.Id,
            Id,
            subOrder.VendorStoreId,
            subOrder.SubOrderNumber,
            previous,
            VendorOrderStatus.Refunded,
            utcNow));

        RaiseDomainEvent(new VendorOrderRefundedDomainEvent(
            subOrder.Id,
            Id,
            subOrder.VendorStoreId,
            refundableCustomerAmount,
            subOrder.SubtotalAmount.Currency,
            utcNow));

        return subOrder;
    }

    /// <summary>
    /// Submits a refund request awaiting vendor or admin approval for a shipped or delivered sub-order.
    /// </summary>
    public VendorOrder SubmitVendorOrderRefundRequest(Guid vendorOrderId, string? reason, DateTimeOffset utcNow)
    {
        var subOrder = GetVendorOrder(vendorOrderId);
        subOrder.RequestRefundApproval(reason, utcNow);

        RaiseDomainEvent(new VendorOrderRefundRequestedDomainEvent(
            subOrder.Id,
            Id,
            subOrder.VendorStoreId,
            subOrder.SubOrderNumber,
            subOrder.RefundReason,
            utcNow));

        return subOrder;
    }

    /// <summary>
    /// Resolves a pending refund request by either approving (issuing the refund) or rejecting it.
    /// </summary>
    public VendorOrder ReviewVendorOrderRefund(Guid vendorOrderId, bool approve, string? note, DateTimeOffset utcNow)
    {
        var subOrder = GetVendorOrder(vendorOrderId);
        var previous = subOrder.Status;
        subOrder.ResolveRefundRequest(approve, note, utcNow);

        if (!approve)
        {
            return subOrder;
        }

        var refundableCustomerAmount = CalculateRefundableCustomerAmount(vendorOrderId);
        subOrder.TransitionTo(VendorOrderStatus.Refunded, null, utcNow);
        SyncStatusFromVendorOrders();

        RaiseDomainEvent(new VendorOrderStatusChangedDomainEvent(
            subOrder.Id,
            Id,
            subOrder.VendorStoreId,
            subOrder.SubOrderNumber,
            previous,
            VendorOrderStatus.Refunded,
            utcNow));

        RaiseDomainEvent(new VendorOrderRefundedDomainEvent(
            subOrder.Id,
            Id,
            subOrder.VendorStoreId,
            refundableCustomerAmount,
            subOrder.SubtotalAmount.Currency,
            utcNow));

        return subOrder;
    }

    private VendorOrder GetVendorOrder(Guid vendorOrderId) =>
        _vendorOrders.FirstOrDefault(v => v.Id == vendorOrderId)
        ?? throw new DomainRuleViolationException(
            "VENDOR_ORDER_NOT_FOUND",
            $"Vendor sub-order '{vendorOrderId}' was not found in order '{OrderNumber}'.");

    private void SyncStatusFromVendorOrders()
    {
        var active = _vendorOrders.Where(v => v.Status != VendorOrderStatus.Cancelled).ToList();
        if (active.Count == 0)
        {
            Status = MasterOrderStatus.Cancelled;
            return;
        }

        if (active.All(v => v.Status == VendorOrderStatus.Refunded))
        {
            Status = MasterOrderStatus.Refunded;
            return;
        }

        if (active.All(v => v.Status == VendorOrderStatus.Delivered || v.Status == VendorOrderStatus.Refunded)
            && active.Any(v => v.Status == VendorOrderStatus.Delivered))
        {
            Status = MasterOrderStatus.Completed;
        }
    }
}

/// <summary>
/// Per-vendor split sub-order with independent fulfillment state machine and 90/10 revenue split.
/// </summary>
public sealed class VendorOrder : Entity
{
    private readonly List<OrderItem> _items = [];

    private static readonly IReadOnlyDictionary<VendorOrderStatus, VendorOrderStatus[]> AllowedTransitions =
        new Dictionary<VendorOrderStatus, VendorOrderStatus[]>
        {
            [VendorOrderStatus.Reserved] = [VendorOrderStatus.Paid, VendorOrderStatus.Cancelled],
            [VendorOrderStatus.Paid] = [VendorOrderStatus.Processing, VendorOrderStatus.Refunded],
            [VendorOrderStatus.Processing] = [VendorOrderStatus.Shipped, VendorOrderStatus.Refunded],
            [VendorOrderStatus.Shipped] = [VendorOrderStatus.Delivered, VendorOrderStatus.Refunded],
            [VendorOrderStatus.Delivered] = [VendorOrderStatus.Refunded],
            [VendorOrderStatus.Cancelled] = [],
            [VendorOrderStatus.Refunded] = []
        };

    public string SubOrderNumber { get; private set; } = string.Empty;
    public Guid MasterOrderId { get; private set; }
    public Guid VendorStoreId { get; private set; }
    public VendorOrderStatus Status { get; private set; }
    public Money SubtotalAmount { get; private set; }
    public Money PlatformFeeAmount { get; private set; }
    public Money VendorNetAmount { get; private set; }
    public string? TrackingCode { get; private set; }
    public RefundRequestStatus RefundRequestStatus { get; private set; }
    public string? RefundReason { get; private set; }
    public string? RefundReviewNote { get; private set; }
    public DateTimeOffset? RefundRequestedAtUtc { get; private set; }
    public DateTimeOffset? RefundReviewedAtUtc { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public IReadOnlyCollection<OrderItem> Items => _items.AsReadOnly();

    private VendorOrder() { }

    internal VendorOrder(
        Guid id,
        string subOrderNumber,
        Guid masterOrderId,
        Guid vendorStoreId,
        Money subtotalAmount,
        Money platformFeeAmount,
        Money vendorNetAmount,
        IEnumerable<OrderItem> items,
        DateTimeOffset utcNow)
    {
        Id = id;
        SubOrderNumber = subOrderNumber;
        MasterOrderId = masterOrderId;
        VendorStoreId = vendorStoreId;
        Status = VendorOrderStatus.Reserved;
        RefundRequestStatus = RefundRequestStatus.None;
        SubtotalAmount = subtotalAmount;
        PlatformFeeAmount = platformFeeAmount;
        VendorNetAmount = vendorNetAmount;
        CreatedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
        _items.AddRange(items);
    }

    public void EnsureOwnedBy(Guid vendorStoreId)
    {
        if (VendorStoreId != vendorStoreId)
        {
            throw new DomainRuleViolationException(
                "VENDOR_OWNERSHIP_DENIED",
                $"Sub-order '{SubOrderNumber}' does not belong to vendor '{vendorStoreId}'.");
        }
    }

    internal void TransitionTo(VendorOrderStatus targetStatus, string? trackingCode, DateTimeOffset utcNow)
    {
        if (!AllowedTransitions.TryGetValue(Status, out var allowed) || !allowed.Contains(targetStatus))
        {
            throw new InvalidStateTransitionException(
                "SUBORDER_INVALID_TRANSITION",
                $"Cannot transition sub-order '{SubOrderNumber}' from '{Status}' to '{targetStatus}'.");
        }

        if (targetStatus == VendorOrderStatus.Shipped && !string.IsNullOrWhiteSpace(trackingCode))
        {
            TrackingCode = trackingCode.Trim();
        }

        Status = targetStatus;
        UpdatedAtUtc = utcNow;
    }

    internal void MarkImmediateRefund(string? reason, DateTimeOffset utcNow)
    {
        RefundRequestStatus = RefundRequestStatus.Approved;
        RefundReason = NormalizeNote(reason, 400);
        RefundRequestedAtUtc ??= utcNow;
        RefundReviewedAtUtc = utcNow;
    }

    internal void RequestRefundApproval(string? reason, DateTimeOffset utcNow)
    {
        if (Status is not (VendorOrderStatus.Shipped or VendorOrderStatus.Delivered))
        {
            throw new InvalidStateTransitionException(
                "REFUND_APPROVAL_NOT_REQUIRED",
                $"Sub-order '{SubOrderNumber}' in status '{Status}' does not require vendor approval.");
        }

        if (RefundRequestStatus == RefundRequestStatus.PendingApproval)
        {
            throw new DomainRuleViolationException(
                "REFUND_ALREADY_PENDING",
                $"A refund request for sub-order '{SubOrderNumber}' is already awaiting approval.");
        }

        RefundRequestStatus = RefundRequestStatus.PendingApproval;
        RefundReason = NormalizeNote(reason, 400);
        RefundReviewNote = null;
        RefundRequestedAtUtc = utcNow;
        RefundReviewedAtUtc = null;
        UpdatedAtUtc = utcNow;
    }

    internal void ResolveRefundRequest(bool approve, string? note, DateTimeOffset utcNow)
    {
        if (RefundRequestStatus != RefundRequestStatus.PendingApproval)
        {
            throw new InvalidStateTransitionException(
                "REFUND_REQUEST_NOT_PENDING",
                $"Sub-order '{SubOrderNumber}' has no pending refund approval request.");
        }

        RefundRequestStatus = approve ? RefundRequestStatus.Approved : RefundRequestStatus.Rejected;
        RefundReviewNote = NormalizeNote(note, 400);
        RefundReviewedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
    }

    private static string? NormalizeNote(string? value, int maxLen)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        return trimmed.Length <= maxLen ? trimmed : trimmed[..maxLen];
    }
}

/// <summary>
/// Immutable snapshot of a purchased product line inside a vendor sub-order.
/// </summary>
public sealed class OrderItem : Entity
{
    public Guid VendorOrderId { get; private set; }
    public Guid ProductId { get; private set; }
    public string SkuSnapshot { get; private set; } = string.Empty;
    public string ProductNameEnSnapshot { get; private set; } = string.Empty;
    public string ProductNameArSnapshot { get; private set; } = string.Empty;
    public int Quantity { get; private set; }
    public Money UnitPrice { get; private set; }

    private OrderItem() { }

    internal OrderItem(
        Guid vendorOrderId,
        Guid productId,
        string skuSnapshot,
        string productNameEnSnapshot,
        string productNameArSnapshot,
        int quantity,
        Money unitPrice)
    {
        Id = Guid.NewGuid();
        VendorOrderId = vendorOrderId;
        ProductId = productId;
        SkuSnapshot = skuSnapshot;
        ProductNameEnSnapshot = productNameEnSnapshot;
        ProductNameArSnapshot = productNameArSnapshot;
        Quantity = quantity;
        UnitPrice = unitPrice;
    }

    public Money LineTotal => UnitPrice.Multiply(Quantity);
}

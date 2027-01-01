using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FluentValidation;
using SouqCore.Application.Abstractions;
using SouqCore.Application.Common;
using SouqCore.Domain.Common;
using SouqCore.Domain.Entities;
using SouqCore.Domain.Enums;

namespace SouqCore.Application.Features.Orders;

public sealed record OrderItemDto(
    Guid ProductId,
    string Sku,
    string NameEn,
    string NameAr,
    int Quantity,
    decimal UnitPrice,
    decimal LineTotal);

public sealed record VendorOrderDto(
    Guid Id,
    string SubOrderNumber,
    Guid VendorStoreId,
    string VendorNameEn,
    string VendorNameAr,
    VendorOrderStatus Status,
    decimal SubtotalAmount,
    decimal PlatformFeeAmount,
    decimal VendorNetAmount,
    string Currency,
    string? TrackingCode,
    DateTimeOffset UpdatedAtUtc,
    IReadOnlyList<OrderItemDto> Items,
    RefundRequestStatus RefundRequestStatus = RefundRequestStatus.None,
    string? RefundReason = null,
    string? RefundReviewNote = null,
    DateTimeOffset? RefundRequestedAtUtc = null,
    DateTimeOffset? RefundReviewedAtUtc = null);

public sealed record MasterOrderDto(
    Guid Id,
    string OrderNumber,
    Guid CustomerId,
    MasterOrderStatus Status,
    decimal TotalAmount,
    string Currency,
    string ShippingCity,
    string ShippingAddress,
    string? StripePaymentIntentId,
    DateTimeOffset ReservationExpiresAtUtc,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? PaidAtUtc,
    IReadOnlyList<VendorOrderDto> VendorOrders,
    decimal DiscountAmount = 0m,
    string? CouponCode = null);

public sealed record CheckoutLineRequest(Guid ProductId, int Quantity);

public sealed record CreateCheckoutCommand(
    string ShippingCity,
    string ShippingAddress,
    string IdempotencyKey,
    IReadOnlyList<CheckoutLineRequest>? ExplicitLines = null,
    string? PaymentProvider = null,
    string? ReturnUrl = null,
    string? CouponCode = null) : ICommand<CheckoutResponse>;

public sealed record CheckoutResponse(
    MasterOrderDto Order,
    string ClientSecret,
    bool IsIdempotentReplay,
    string PaymentProvider = "Simulation",
    string? CheckoutUrl = null);

public sealed class CreateCheckoutValidator : AbstractValidator<CreateCheckoutCommand>
{
    public CreateCheckoutValidator()
    {
        RuleFor(x => x.ShippingCity).NotEmpty().MaximumLength(100);
        RuleFor(x => x.ShippingAddress).NotEmpty().MaximumLength(250);
        RuleFor(x => x.IdempotencyKey).NotEmpty().MinimumLength(6).MaximumLength(128);
        RuleForEach(x => x.ExplicitLines)
            .ChildRules(line =>
            {
                line.RuleFor(l => l.ProductId).NotEmpty();
                line.RuleFor(l => l.Quantity).InclusiveBetween(1, Cart.MaxQuantityPerLine);
            })
            .When(x => x.ExplicitLines is not null);
    }
}

internal static class OrderMapper
{
    public static VendorOrderDto MapSubOrder(VendorOrder v, VendorStore? store) =>
        new(
            v.Id,
            v.SubOrderNumber,
            v.VendorStoreId,
            store?.NameEn ?? "Vendor",
            store?.NameAr ?? "متجر",
            v.Status,
            v.SubtotalAmount.Amount,
            v.PlatformFeeAmount.Amount,
            v.VendorNetAmount.Amount,
            v.SubtotalAmount.Currency,
            v.TrackingCode,
            v.UpdatedAtUtc,
            v.Items.Select(i => new OrderItemDto(
                i.ProductId,
                i.SkuSnapshot,
                i.ProductNameEnSnapshot,
                i.ProductNameArSnapshot,
                i.Quantity,
                i.UnitPrice.Amount,
                i.LineTotal.Amount)).ToList(),
            v.RefundRequestStatus,
            v.RefundReason,
            v.RefundReviewNote,
            v.RefundRequestedAtUtc,
            v.RefundReviewedAtUtc);

    public static MasterOrderDto Map(MasterOrder order, IReadOnlyDictionary<Guid, VendorStore> storeMap)
    {
        var subDtos = order.VendorOrders
            .Select(v =>
            {
                storeMap.TryGetValue(v.VendorStoreId, out var store);
                return MapSubOrder(v, store);
            })
            .ToList();

        return new MasterOrderDto(
            order.Id,
            order.OrderNumber,
            order.CustomerId,
            order.Status,
            order.TotalAmount.Amount,
            order.TotalAmount.Currency,
            order.ShippingCity,
            order.ShippingAddress,
            order.StripePaymentIntentId,
            order.ReservationExpiresAtUtc,
            order.CreatedAtUtc,
            order.PaidAtUtc,
            subDtos,
            order.DiscountAmount,
            order.CouponCode);
    }
}

internal sealed class CreateCheckoutHandler(
    ICurrentUserService currentUser,
    ICartRepository carts,
    IProductRepository products,
    IVendorStoreRepository stores,
    IInventoryRepository inventories,
    IOrderRepository orders,
    IReliabilityRepository reliability,
    IDistributedLockService lockService,
    IStripeGateway stripeGateway,
    IRealtimeNotifier realtimeNotifier,
    IUnitOfWork unitOfWork,
    IClock clock,
    IUserRepository? users = null,
    IPaymobGateway? paymobGateway = null,
    ICouponRepository? coupons = null,
    IPlatformSettingRepository? settings = null) : ICommandHandler<CreateCheckoutCommand, CheckoutResponse>
{
    public async Task<CheckoutResponse> HandleAsync(CreateCheckoutCommand command, CancellationToken ct)
    {
        currentUser.RequireRole(UserRole.Customer);
        var customerId = currentUser.RequireUserId();
        var now = clock.UtcNow;

        var trimmedKey = command.IdempotencyKey.Trim();
        var provider = NormalizeProvider(command.PaymentProvider);
        var normalizedCoupon = string.IsNullOrWhiteSpace(command.CouponCode) ? null : command.CouponCode.Trim().ToUpperInvariant();
        var usedCart = command.ExplicitLines is null || command.ExplicitLines.Count == 0;
        Cart? cart = usedCart ? await carts.GetByCustomerIdAsync(customerId, ct) : null;

        var existingIdem = await reliability.GetIdempotencyRecordAsync(trimmedKey, ct);
        if (existingIdem is not null)
        {
            var metaPrefix = ComputeMetadataHash(customerId, command.ShippingCity, command.ShippingAddress, provider, normalizedCoupon);
            if (usedCart && (cart is null || cart.Items.Count == 0))
            {
                if (!existingIdem.RequestHash.StartsWith($"{metaPrefix}:", StringComparison.Ordinal))
                {
                    throw new DomainRuleViolationException(
                        "IDEMPOTENCY_PAYLOAD_MISMATCH",
                        $"Idempotency-Key '{trimmedKey}' was reused with a different request payload.");
                }
            }
            else
            {
                var currentLines = MergeLines(usedCart
                    ? cart!.Items.Select(i => new CheckoutLineRequest(i.ProductId, i.Quantity))
                    : command.ExplicitLines!);
                existingIdem.EnsureMatchesRequestHash(ComputeRequestHash(metaPrefix, currentLines));
            }

            var cached = JsonSerializer.Deserialize<CheckoutResponse>(existingIdem.ResponseBodyJson)
                ?? throw new ConflictAppException("IDEMPOTENCY_CORRUPT", "Stored idempotency response could not be read.");
            return cached with { IsIdempotentReplay = true };
        }

        IReadOnlyList<CheckoutLineRequest> requestedLines;
        if (usedCart)
        {
            if (cart is null || cart.Items.Count == 0)
            {
                throw new DomainRuleViolationException("CART_EMPTY", "Your shopping cart is empty.");
            }

            requestedLines = MergeLines(cart.Items.Select(i => new CheckoutLineRequest(i.ProductId, i.Quantity)));
        }
        else
        {
            requestedLines = MergeLines(command.ExplicitLines!);
        }

        foreach (var line in requestedLines)
        {
            if (line.Quantity > Cart.MaxQuantityPerLine)
            {
                throw new DomainRuleViolationException(
                    "CART_MAX_QTY_EXCEEDED",
                    $"Maximum quantity per product line is {Cart.MaxQuantityPerLine}.");
            }
        }

        var requestHash = ComputeRequestHash(
            ComputeMetadataHash(customerId, command.ShippingCity, command.ShippingAddress, provider, normalizedCoupon),
            requestedLines);

        var productIds = requestedLines.Select(l => l.ProductId).OrderBy(id => id).ToList();
        var acquiredLocks = new List<IAsyncDisposable>(productIds.Count);

        try
        {
            foreach (var productId in productIds)
            {
                var handle = await lockService.TryAcquireAsync($"lock:product:{productId}", TimeSpan.FromSeconds(15), ct);
                if (handle is null)
                {
                    throw new ConflictAppException(
                        "STOCK_LOCK_CONTENTION",
                        "Another checkout is currently reserving this product. Please retry.");
                }
                acquiredLocks.Add(handle);
            }

            var productMap = (await products.GetByIdsAsync(productIds, ct)).ToDictionary(p => p.Id);
            if (productMap.Count != productIds.Count)
            {
                throw new NotFoundAppException("PRODUCT_NOT_FOUND", "One or more products no longer exist.");
            }

            var storeMap = (await stores.ListAllAsync(null, ct)).ToDictionary(s => s.Id);
            var invMap = (await inventories.GetByProductIdsAsync(productIds, ct)).ToDictionary(i => i.ProductId);

            var checkoutInputs = new List<CheckoutLineInput>(requestedLines.Count);
            foreach (var line in requestedLines)
            {
                var product = productMap[line.ProductId];
                if (!storeMap.TryGetValue(product.VendorStoreId, out var store))
                {
                    throw new NotFoundAppException("VENDOR_NOT_FOUND", "Vendor store not found.");
                }

                checkoutInputs.Add(new CheckoutLineInput(store, product, line.Quantity));
            }

            var orderNumber = $"SC-{now:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
            var platformCfg = settings is not null ? await settings.GetAsync(ct) : null;
            if (platformCfg is not null)
            {
                if (platformCfg.MaintenanceModeEnabled)
                {
                    throw new ForbiddenAppException("MAINTENANCE_MODE", "Checkout is temporarily paused during scheduled platform maintenance.");
                }
                if (provider == "Paymob" && !platformCfg.PaymobCheckoutEnabled)
                {
                    throw new DomainRuleViolationException("PROVIDER_DISABLED", "Paymob checkout is currently paused by system administration.");
                }
                if (provider == "Simulation" && !platformCfg.CardSandboxEnabled)
                {
                    throw new DomainRuleViolationException("PROVIDER_DISABLED", "Sandbox card checkout is currently paused by system administration.");
                }
                if (provider == "Stripe" && !stripeGateway.IsLiveMode && !platformCfg.CardSandboxEnabled)
                {
                    throw new DomainRuleViolationException("PROVIDER_DISABLED", "Sandbox card checkout is currently paused by system administration.");
                }
                if (!string.IsNullOrWhiteSpace(normalizedCoupon) && !platformCfg.PromoCodesEnabled)
                {
                    throw new DomainRuleViolationException("PROMOS_DISABLED", "Promotional codes are currently disabled.");
                }
            }

            var grossSubtotal = checkoutInputs.Sum(c => c.Product.Price.Multiply(c.Quantity).Amount);
            decimal couponDiscount = 0m;
            if (!string.IsNullOrWhiteSpace(normalizedCoupon) && coupons is not null)
            {
                var coupon = await coupons.GetByCodeAsync(normalizedCoupon, ct)
                    ?? throw new NotFoundAppException("COUPON_NOT_FOUND", $"Promo code '{normalizedCoupon}' was not found.");
                couponDiscount = coupon.CalculateDiscountUsd(grossSubtotal, now);
            }

            TimeSpan? holdDuration = platformCfg is not null
                ? TimeSpan.FromMinutes(platformCfg.ReservationTimeoutMinutes)
                : null;

            var order = MasterOrder.CreateReserved(
                orderNumber,
                customerId,
                command.ShippingCity,
                command.ShippingAddress,
                trimmedKey,
                checkoutInputs,
                now,
                holdDuration,
                normalizedCoupon,
                couponDiscount);

            var createdReservations = new List<InventoryReservation>(requestedLines.Count);
            var lowStockAlerts = new List<(Guid VendorId, Guid ProductId, string Sku, int Avail)>();

            // TX 1: Reserve inventory & persist MasterOrder (cart remains intact until payment intent succeeds)
            await unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                foreach (var line in requestedLines)
                {
                    if (!invMap.TryGetValue(line.ProductId, out var inv))
                    {
                        throw new NotFoundAppException("INVENTORY_NOT_FOUND", "Inventory record missing.");
                    }

                    inv.Reserve(line.Quantity, now);
                    var reservation = InventoryReservation.Create(order.Id, line.ProductId, line.Quantity, now, holdDuration);
                    createdReservations.Add(reservation);
                    await inventories.AddReservationAsync(reservation, token);

                    if (inv.IsLowStock)
                    {
                        var prod = productMap[line.ProductId];
                        lowStockAlerts.Add((prod.VendorStoreId, prod.Id, prod.Sku.Value, inv.AvailableQuantity));
                    }
                }

                await orders.AddAsync(order, token);
                await unitOfWork.SaveChangesAsync(token);
                return true;
            }, ct);

            // External call: Create PaymentIntent (Stripe / Simulation) or Paymob Intention with Saga compensation
            string paymentRef;
            string clientSecret;
            string? checkoutUrl = null;
            try
            {
                if (string.Equals(provider, "Paymob", StringComparison.OrdinalIgnoreCase))
                {
                    if (paymobGateway is null || !paymobGateway.IsConfigured)
                    {
                        throw new DomainRuleViolationException("PAYMOB_NOT_CONFIGURED", "Paymob gateway is not configured.");
                    }

                    var customerEntity = users is not null ? await users.GetByIdAsync(customerId, ct) : null;
                    var paymobCustomer = new PaymobIntentionCustomer(
                        customerEntity?.FullName ?? "SouqCore Customer",
                        customerEntity?.Email ?? "customer@souqcore.dev",
                        command.ShippingCity,
                        command.ShippingAddress);

                    var paymobItems = requestedLines.Select(l =>
                    {
                        var p = productMap[l.ProductId];
                        return new PaymobIntentionItem(p.NameEn, p.Price.Amount, l.Quantity, p.Sku.Value);
                    }).ToList();

                    var intention = await paymobGateway.CreateIntentionAsync(
                        order.Id,
                        order.OrderNumber,
                        order.TotalAmount.Amount,
                        paymobCustomer,
                        paymobItems,
                        command.ReturnUrl,
                        ct);

                    paymentRef = $"paymob:{intention.IntentionOrderId}";
                    clientSecret = intention.ClientSecret;
                    checkoutUrl = intention.CheckoutUrl;
                    provider = "Paymob";
                }
                else
                {
                    var payment = await stripeGateway.CreatePaymentIntentAsync(
                        order.Id,
                        order.OrderNumber,
                        order.TotalAmount.Amount,
                        order.TotalAmount.Currency,
                        trimmedKey,
                        ct);
                    paymentRef = payment.PaymentIntentId;
                    clientSecret = payment.ClientSecret;
                    checkoutUrl = payment.CheckoutUrl;
                }
            }
            catch
            {
                await unitOfWork.ExecuteInTransactionAsync(async token =>
                {
                    order.Cancel(now);
                    foreach (var res in createdReservations)
                    {
                        res.Release(now);
                        if (invMap.TryGetValue(res.ProductId, out var inv))
                        {
                            inv.ReleaseReservation(res.Quantity, now);
                        }
                    }

                    await unitOfWork.SaveChangesAsync(token);
                    return true;
                }, CancellationToken.None);

                throw;
            }

            order.AttachPaymentIntent(paymentRef);

            var response = new CheckoutResponse(
                OrderMapper.Map(order, storeMap),
                clientSecret,
                IsIdempotentReplay: false,
                PaymentProvider: provider,
                CheckoutUrl: checkoutUrl);

            // TX 2: Finalize PaymentIntent link, record Idempotency & Outbox atomically.
            // Note: Cart is intentionally preserved until payment actually succeeds (in SettlePaidOrderAsync)
            // so customers never lose their bag if they abandon checkout or a card declines.
            await unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                await reliability.AddIdempotencyRecordAsync(
                    IdempotencyRecord.Create(
                        trimmedKey,
                        requestHash,
                        201,
                        JsonSerializer.Serialize(response),
                        now),
                    token);

                await reliability.AddOutboxMessageAsync(
                    OutboxMessage.Create(
                        "OrderReserved",
                        JsonSerializer.Serialize(new { order.Id, order.OrderNumber, order.TotalAmount.Amount }),
                        now),
                    token);

                await unitOfWork.SaveChangesAsync(token);
                return true;
            }, ct);

            foreach (var alert in lowStockAlerts)
            {
                await realtimeNotifier.NotifyLowStockAsync(alert.VendorId, alert.ProductId, alert.Sku, alert.Avail, ct);
            }

            return response;
        }
        finally
        {
            foreach (var handle in acquiredLocks)
            {
                await handle.DisposeAsync();
            }
        }
    }

    private static string NormalizeProvider(string? requested)
    {
        if (string.IsNullOrWhiteSpace(requested)) return "Simulation";
        return requested.Trim().ToLowerInvariant() switch
        {
            "simulation" => "Simulation",
            "stripe" => "Stripe",
            "paymob" => "Paymob",
            _ => throw new DomainRuleViolationException(
                "UNSUPPORTED_PAYMENT_PROVIDER",
                $"Payment provider '{requested}' is not supported. Use Simulation, Stripe, or Paymob.")
        };
    }

    private static IReadOnlyList<CheckoutLineRequest> MergeLines(IEnumerable<CheckoutLineRequest> lines) =>
        lines
            .GroupBy(l => l.ProductId)
            .Select(g => new CheckoutLineRequest(g.Key, g.Sum(x => x.Quantity)))
            .ToList();

    private static string ComputeMetadataHash(Guid customerId, string city, string address, string provider, string? couponCode = null)
    {
        var meta = $"{customerId}|{city.Trim().ToLowerInvariant()}|{address.Trim().ToLowerInvariant()}|{provider}|{couponCode ?? ""}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(meta)));
    }

    private static string ComputeRequestHash(
        string metadataHash,
        IEnumerable<CheckoutLineRequest> lines)
    {
        var lineSpec = string.Join(";", lines.OrderBy(l => l.ProductId).Select(l => $"{l.ProductId}:{l.Quantity}"));
        var lineHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(lineSpec)));
        return $"{metadataHash}:{lineHash}";
    }
}

public sealed record CancelMyOrderCommand(Guid MasterOrderId) : ICommand<MasterOrderDto>;

internal sealed class CancelMyOrderHandler(
    ICurrentUserService currentUser,
    IOrderRepository orders,
    IVendorStoreRepository stores,
    IInventoryRepository inventories,
    IRealtimeNotifier realtimeNotifier,
    IUnitOfWork unitOfWork,
    IClock clock,
    IDistributedLockService? lockService = null) : ICommandHandler<CancelMyOrderCommand, MasterOrderDto>
{
    public async Task<MasterOrderDto> HandleAsync(CancelMyOrderCommand command, CancellationToken ct)
    {
        currentUser.RequireRole(UserRole.Customer);
        var customerId = currentUser.RequireUserId();

        var order = await orders.GetByIdAsync(command.MasterOrderId, ct)
            ?? throw new NotFoundAppException("ORDER_NOT_FOUND", "Order was not found.");

        if (order.CustomerId != customerId)
        {
            throw new ForbiddenAppException("ORDER_OWNERSHIP_DENIED", "You can only cancel your own orders.");
        }

        await using var orderLock = await OrderLifecycleLock.AcquireAsync(lockService, order.Id, ct);
        order = await orders.GetByIdAsync(command.MasterOrderId, ct)
            ?? throw new NotFoundAppException("ORDER_NOT_FOUND", "Order was not found.");

        var now = clock.UtcNow;
        await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            order.Cancel(now);
            var reservations = await inventories.ListByMasterOrderAsync(order.Id, token);
            var invMap = (await inventories.GetByProductIdsAsync(reservations.Select(r => r.ProductId).ToList(), token))
                .ToDictionary(i => i.ProductId);

            foreach (var res in reservations.Where(r => r.Status == ReservationStatus.Active))
            {
                res.Release(now);
                if (invMap.TryGetValue(res.ProductId, out var inv))
                {
                    inv.ReleaseReservation(res.Quantity, now);
                }
            }

            await unitOfWork.SaveChangesAsync(token);
            return true;
        }, ct);

        await realtimeNotifier.NotifyMasterOrderUpdatedAsync(order.CustomerId, order.Id, order.OrderNumber, order.Status, ct);

        var storeMap = (await stores.ListAllAsync(null, ct)).ToDictionary(s => s.Id);
        return OrderMapper.Map(order, storeMap);
    }
}

public sealed record ProcessStripeWebhookCommand(string PayloadJson, string SignatureHeader)
    : ICommand<WebhookProcessResult>;

public sealed record WebhookProcessResult(
    string EventId,
    string EventType,
    bool AlreadyProcessed,
    bool LatePaymentRefundTriggered = false);

internal sealed class ProcessStripeWebhookHandler(
    IStripeGateway stripeGateway,
    IReliabilityRepository reliability,
    IOrderRepository orders,
    ICartRepository carts,
    IInventoryRepository inventories,
    ILedgerRepository ledger,
    IRealtimeNotifier realtimeNotifier,
    IUnitOfWork unitOfWork,
    IClock clock,
    ICouponRepository? coupons = null,
    INotificationRepository? notifications = null,
    IVendorStoreRepository? stores = null,
    IPlatformSettingRepository? settings = null,
    IDistributedLockService? lockService = null) : ICommandHandler<ProcessStripeWebhookCommand, WebhookProcessResult>
{
    public async Task<WebhookProcessResult> HandleAsync(ProcessStripeWebhookCommand command, CancellationToken ct)
    {
        var verified = stripeGateway.VerifyAndParseWebhook(command.PayloadJson, command.SignatureHeader);
        if (verified.PaymentIntentId.StartsWith("paymob:", StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainRuleViolationException(
                "STRIPE_PROVIDER_MISMATCH",
                "Stripe webhook cannot settle a Paymob payment order.");
        }

        if (!stripeGateway.IsLiveMode &&
            (verified.EventType == "payment_intent.succeeded" || verified.EventType == "payment_intent.payment_failed"))
        {
            if (!verified.PaymentIntentId.StartsWith("pi_sim_", StringComparison.Ordinal))
            {
                throw new UnauthorizedAppException(
                    "STRIPE_SIMULATION_MISMATCH",
                    "Simulated Stripe webhook may only settle simulated payment intents.");
            }

            if (settings is not null)
            {
                var cfg = await settings.GetAsync(ct);
                if (cfg is { CardSandboxEnabled: false })
                {
                    throw new ForbiddenAppException(
                        "SIMULATION_DISABLED",
                        "Sandbox card settlement is disabled by system administration.");
                }
            }
        }

        var existing = await reliability.GetWebhookEventAsync("Stripe", verified.EventId, ct);
        if (existing is not null)
        {
            return new WebhookProcessResult(verified.EventId, verified.EventType, AlreadyProcessed: true);
        }

        var now = clock.UtcNow;
        if (verified.EventType == "payment_intent.succeeded")
        {
            var order = await orders.GetByPaymentIntentIdAsync(verified.PaymentIntentId, ct)
                ?? throw new NotFoundAppException("ORDER_NOT_FOUND", $"No order found for PaymentIntent '{verified.PaymentIntentId}'.");

            return await OrderPaymentSettlement.SettlePaidOrderAsync(
                order,
                provider: "Stripe",
                eventId: verified.EventId,
                eventType: verified.EventType,
                rawPayloadJson: verified.RawPayloadJson,
                paymentRefForMarkPaid: verified.PaymentIntentId,
                ledgerRefId: verified.PaymentIntentId,
                refundLateAsync: () => stripeGateway.RefundPaymentAsync(
                    verified.PaymentIntentId,
                    order.TotalAmount.Amount,
                    order.TotalAmount.Currency,
                    $"late-refund:{verified.EventId}",
                    ct),
                orders, reliability, carts, inventories, ledger, realtimeNotifier, unitOfWork, now, ct, coupons, notifications, stores, lockService);
        }

        if (verified.EventType == "payment_intent.payment_failed")
        {
            var order = await orders.GetByPaymentIntentIdAsync(verified.PaymentIntentId, ct);
            if (order is not null)
            {
                await using var orderLock = await OrderLifecycleLock.AcquireAsync(lockService, order.Id, ct);
                order = await orders.GetByIdAsync(order.Id, ct);
                var existingAfterLock = await reliability.GetWebhookEventAsync("Stripe", verified.EventId, ct);
                if (existingAfterLock is not null)
                {
                    return new WebhookProcessResult(verified.EventId, existingAfterLock.EventType, AlreadyProcessed: true);
                }

                if (order is not null && order.Status == MasterOrderStatus.Reserved)
                {
                    await OrderPaymentSettlement.CancelFailedReservedOrderAsync(
                        order, "Stripe", verified.EventId, verified.EventType, verified.RawPayloadJson,
                        reliability, inventories, realtimeNotifier, unitOfWork, now, ct, notifications);
                }
                else
                {
                    await reliability.AddWebhookEventAsync(
                        WebhookEvent.Create("Stripe", verified.EventId, verified.EventType, verified.RawPayloadJson, now),
                        ct);
                    await unitOfWork.SaveChangesAsync(ct);
                }
            }
            else
            {
                await reliability.AddWebhookEventAsync(
                    WebhookEvent.Create("Stripe", verified.EventId, verified.EventType, verified.RawPayloadJson, now),
                    ct);
                await unitOfWork.SaveChangesAsync(ct);
            }

            return new WebhookProcessResult(verified.EventId, verified.EventType, AlreadyProcessed: false);
        }

        await reliability.AddWebhookEventAsync(
            WebhookEvent.Create("Stripe", verified.EventId, verified.EventType, verified.RawPayloadJson, now),
            ct);
        await unitOfWork.SaveChangesAsync(ct);
        return new WebhookProcessResult(verified.EventId, verified.EventType, AlreadyProcessed: false);
    }
}

public sealed record ProcessPaymobWebhookCommand(string PayloadJson, string? Hmac = null)
    : ICommand<WebhookProcessResult>;

public sealed record ConfirmPaymobCallbackCommand(IReadOnlyDictionary<string, string> QueryParams)
    : ICommand<WebhookProcessResult>;

internal sealed class ProcessPaymobWebhookHandler(
    IPaymobGateway paymobGateway,
    IReliabilityRepository reliability,
    IOrderRepository orders,
    ICartRepository carts,
    IInventoryRepository inventories,
    ILedgerRepository ledger,
    IRealtimeNotifier realtimeNotifier,
    IUnitOfWork unitOfWork,
    IClock clock,
    ICouponRepository? coupons = null,
    INotificationRepository? notifications = null,
    IVendorStoreRepository? stores = null,
    IDistributedLockService? lockService = null) : ICommandHandler<ProcessPaymobWebhookCommand, WebhookProcessResult>
{
    public async Task<WebhookProcessResult> HandleAsync(ProcessPaymobWebhookCommand command, CancellationToken ct)
    {
        var verified = paymobGateway.VerifyAndParseWebhookJson(command.PayloadJson, command.Hmac);
        return await OrderPaymentSettlement.SettlePaymobAsync(
            verified, paymobGateway, reliability, orders, carts, inventories, ledger, realtimeNotifier, unitOfWork, clock, ct, coupons, notifications, stores, lockService);
    }
}

internal sealed class ConfirmPaymobCallbackHandler(
    IPaymobGateway paymobGateway,
    IReliabilityRepository reliability,
    IOrderRepository orders,
    ICartRepository carts,
    IInventoryRepository inventories,
    ILedgerRepository ledger,
    IRealtimeNotifier realtimeNotifier,
    IUnitOfWork unitOfWork,
    IClock clock,
    ICouponRepository? coupons = null,
    INotificationRepository? notifications = null,
    IVendorStoreRepository? stores = null,
    IDistributedLockService? lockService = null) : ICommandHandler<ConfirmPaymobCallbackCommand, WebhookProcessResult>
{
    public async Task<WebhookProcessResult> HandleAsync(ConfirmPaymobCallbackCommand command, CancellationToken ct)
    {
        var verified = paymobGateway.VerifyAndParseQueryCallback(command.QueryParams);
        return await OrderPaymentSettlement.SettlePaymobAsync(
            verified, paymobGateway, reliability, orders, carts, inventories, ledger, realtimeNotifier, unitOfWork, clock, ct, coupons, notifications, stores, lockService);
    }
}

internal static class OrderLifecycleLock
{
    public static async Task<IAsyncDisposable?> AcquireAsync(
        IDistributedLockService? lockService,
        Guid masterOrderId,
        CancellationToken ct)
    {
        if (lockService is null)
        {
            return null;
        }

        var handle = await lockService.TryAcquireAsync($"order-lifecycle:{masterOrderId:N}", TimeSpan.FromSeconds(15), ct);
        if (handle is null)
        {
            throw new ConflictAppException(
                "ORDER_BUSY",
                "This order is currently being updated by another request. Please retry in a moment.");
        }

        return handle;
    }
}

internal static class OrderPaymentSettlement
{
    public static async Task<WebhookProcessResult> SettlePaymobAsync(
        VerifiedPaymobCallback verified,
        IPaymobGateway paymobGateway,
        IReliabilityRepository reliability,
        IOrderRepository orders,
        ICartRepository carts,
        IInventoryRepository inventories,
        ILedgerRepository ledger,
        IRealtimeNotifier realtimeNotifier,
        IUnitOfWork unitOfWork,
        IClock clock,
        CancellationToken ct,
        ICouponRepository? coupons = null,
        INotificationRepository? notifications = null,
        IVendorStoreRepository? stores = null,
        IDistributedLockService? lockService = null)
    {
        var existing = await reliability.GetWebhookEventAsync("Paymob", verified.EventId, ct);
        if (existing is not null)
        {
            return new WebhookProcessResult(verified.EventId, existing.EventType, AlreadyProcessed: true);
        }

        if (verified.Pending)
        {
            return new WebhookProcessResult(verified.EventId, "paymob.transaction.pending", AlreadyProcessed: false);
        }

        var order = await orders.GetByPaymentIntentIdAsync($"paymob:{verified.PaymobOrderId}", ct);
        if (order is null && !string.IsNullOrWhiteSpace(verified.MerchantOrderReference))
        {
            order = await orders.GetByOrderNumberAsync(verified.MerchantOrderReference.Trim().ToUpperInvariant(), ct);
        }
        if (order is null)
        {
            throw new NotFoundAppException("ORDER_NOT_FOUND", $"No order found for Paymob order '{verified.PaymobOrderId}'.");
        }

        var now = clock.UtcNow;

        if (verified.Success)
        {
            if (verified.AmountCents <= 0)
            {
                throw new DomainRuleViolationException(
                    "PAYMOB_AMOUNT_INVALID",
                    "Paymob transaction amount must be positive.");
            }

            if (!string.IsNullOrWhiteSpace(verified.Currency) &&
                !string.Equals(verified.Currency, paymobGateway.Currency, StringComparison.OrdinalIgnoreCase))
            {
                throw new DomainRuleViolationException(
                    "PAYMOB_CURRENCY_MISMATCH",
                    $"Paymob transaction currency '{verified.Currency}' does not match expected '{paymobGateway.Currency}'.");
            }

            return await SettlePaidOrderAsync(
                order,
                provider: "Paymob",
                eventId: verified.EventId,
                eventType: "paymob.transaction.succeeded",
                rawPayloadJson: verified.RawPayloadJson,
                paymentRefForMarkPaid: $"paymob:{verified.PaymobOrderId}:{verified.TransactionId}",
                ledgerRefId: $"paymob_txn_{verified.TransactionId}",
                refundLateAsync: () => paymobGateway.RefundTransactionAsync(verified.TransactionId, order.TotalAmount.Amount, ct),
                orders, reliability, carts, inventories, ledger, realtimeNotifier, unitOfWork, now, ct, coupons, notifications, stores, lockService);
        }

        await using var orderLock = await OrderLifecycleLock.AcquireAsync(lockService, order.Id, ct);
        var existingAfterLock = await reliability.GetWebhookEventAsync("Paymob", verified.EventId, ct);
        if (existingAfterLock is not null)
        {
            return new WebhookProcessResult(verified.EventId, existingAfterLock.EventType, AlreadyProcessed: true);
        }

        order = await orders.GetByIdAsync(order.Id, ct) ?? order;
        if (order.Status == MasterOrderStatus.Reserved)
        {
            await CancelFailedReservedOrderAsync(
                order, "Paymob", verified.EventId, "paymob.transaction.failed", verified.RawPayloadJson,
                reliability, inventories, realtimeNotifier, unitOfWork, now, ct, notifications);
        }
        else
        {
            await reliability.AddWebhookEventAsync(
                WebhookEvent.Create("Paymob", verified.EventId, "paymob.transaction.failed", verified.RawPayloadJson, now),
                ct);
            await unitOfWork.SaveChangesAsync(ct);
        }

        return new WebhookProcessResult(verified.EventId, "paymob.transaction.failed", AlreadyProcessed: false);
    }

    public static async Task<WebhookProcessResult> SettlePaidOrderAsync(
        MasterOrder order,
        string provider,
        string eventId,
        string eventType,
        string rawPayloadJson,
        string paymentRefForMarkPaid,
        string ledgerRefId,
        Func<Task<string>> refundLateAsync,
        IOrderRepository orders,
        IReliabilityRepository reliability,
        ICartRepository carts,
        IInventoryRepository inventories,
        ILedgerRepository ledger,
        IRealtimeNotifier realtimeNotifier,
        IUnitOfWork unitOfWork,
        DateTimeOffset now,
        CancellationToken ct,
        ICouponRepository? coupons = null,
        INotificationRepository? notifications = null,
        IVendorStoreRepository? stores = null,
        IDistributedLockService? lockService = null)
    {
        await using var orderLock = await OrderLifecycleLock.AcquireAsync(lockService, order.Id, ct);

        var existingAfterLock = await reliability.GetWebhookEventAsync(provider, eventId, ct);
        if (existingAfterLock is not null)
        {
            return new WebhookProcessResult(eventId, existingAfterLock.EventType, AlreadyProcessed: true);
        }

        order = await orders.GetByIdAsync(order.Id, ct) ?? order;

        if (order.Status == MasterOrderStatus.Cancelled)
        {
            // Prevent double auto-refund if a second webhook with a different EventId arrives for a cancelled order already settled in the ledger.
            var firstVendorStoreId = order.VendorOrders.FirstOrDefault()?.VendorStoreId;
            if (firstVendorStoreId is Guid storeId &&
                (await ledger.ListByVendorAsync(storeId, ct)).Any(e => e.MasterOrderId == order.Id))
            {
                await reliability.AddWebhookEventAsync(
                    WebhookEvent.Create(provider, eventId, eventType, rawPayloadJson, now),
                    ct);
                await unitOfWork.SaveChangesAsync(ct);
                return new WebhookProcessResult(eventId, eventType, AlreadyProcessed: true, LatePaymentRefundTriggered: false);
            }

            var autoRefundId = await refundLateAsync();
            var normalizedRefundRef = string.IsNullOrWhiteSpace(autoRefundId)
                ? $"late_refund:{eventId}"
                : autoRefundId.Trim();

            UserNotification? lateRefundNote = null;
            await unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                var lateLedgerEntries = order.VendorOrders
                    .SelectMany(sub => LedgerEntry.CreateLatePaymentAutoRefundEntries(
                        sub,
                        ledgerRefId,
                        normalizedRefundRef,
                        now))
                    .ToList();
                await ledger.AddRangeAsync(lateLedgerEntries, token);

                if (notifications is not null)
                {
                    lateRefundNote = UserNotification.Create(
                        order.CustomerId,
                        $"Late Payment Auto-Refunded · {order.OrderNumber}",
                        $"تم استرداد الدفع المتأخر تلقائياً · {order.OrderNumber}",
                        $"Your payment of ${order.TotalAmount.Amount:0.00} arrived after reservation expiry and was automatically refunded (Ref: {normalizedRefundRef}).",
                        $"وصلت عملية دفع بمبلغ ${order.TotalAmount.Amount:0.00} بعد انتهاء مهلة الحجز وتم استردادها تلقائياً (المرجع: {normalizedRefundRef}).",
                        NotificationCategory.Payment,
                        "/orders",
                        now);
                    await notifications.AddAsync(lateRefundNote, token);
                }

                await reliability.AddOutboxMessageAsync(
                    OutboxMessage.Create(
                        "LatePaymentAutoRefunded",
                        JsonSerializer.Serialize(new
                        {
                            order.Id,
                            order.OrderNumber,
                            provider,
                            eventId,
                            paymentReferenceId = ledgerRefId,
                            autoRefundId = normalizedRefundRef,
                            ledgerEntryCount = lateLedgerEntries.Count
                        }),
                        now),
                    token);
                await reliability.AddWebhookEventAsync(
                    WebhookEvent.Create(provider, eventId, eventType, rawPayloadJson, now),
                    token);
                await unitOfWork.SaveChangesAsync(token);
                return true;
            }, ct);

            await NotifyOrderUpdatedAsync(order, realtimeNotifier, ct);
            if (lateRefundNote is not null)
            {
                await realtimeNotifier.NotifyUserNotificationAsync(
                    lateRefundNote.UserId,
                    lateRefundNote.Id,
                    lateRefundNote.TitleEn,
                    lateRefundNote.TitleAr,
                    ct);
            }

            return new WebhookProcessResult(eventId, eventType, AlreadyProcessed: false, LatePaymentRefundTriggered: true);
        }

        if (order.Status is MasterOrderStatus.Paid or MasterOrderStatus.Completed or MasterOrderStatus.Refunded)
        {
            await reliability.AddWebhookEventAsync(
                WebhookEvent.Create(provider, eventId, eventType, rawPayloadJson, now),
                ct);
            await unitOfWork.SaveChangesAsync(ct);
            return new WebhookProcessResult(eventId, eventType, AlreadyProcessed: true);
        }

        var createdNotes = await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            order.MarkPaid(paymentRefForMarkPaid, now);

            var reservations = await inventories.ListByMasterOrderAsync(order.Id, token);
            var invMap = (await inventories.GetByProductIdsAsync(reservations.Select(r => r.ProductId).ToList(), token))
                .ToDictionary(i => i.ProductId);

            foreach (var res in reservations.Where(r => r.Status == ReservationStatus.Active))
            {
                res.Commit(now);
                if (invMap.TryGetValue(res.ProductId, out var inv))
                {
                    inv.CommitReservation(res.Quantity, now);
                }
            }

            var saleEntries = order.VendorOrders
                .SelectMany(sub => LedgerEntry.CreateSaleEntries(sub, ledgerRefId, now))
                .ToList();
            await ledger.AddRangeAsync(saleEntries, token);

            var customerCart = await carts.GetByCustomerIdAsync(order.CustomerId, token);
            if (customerCart is not null && customerCart.Items.Count > 0)
            {
                customerCart.Clear(now);
            }

            if (!string.IsNullOrWhiteSpace(order.CouponCode) && coupons is not null)
            {
                var usedCoupon = await coupons.GetByCodeAsync(order.CouponCode, token);
                usedCoupon?.Redeem();
            }

            var notes = new List<UserNotification>();
            if (notifications is not null)
            {
                var customerNote = UserNotification.Create(
                    order.CustomerId,
                    $"Order Confirmed · {order.OrderNumber}",
                    $"تم تأكيد الطلب · {order.OrderNumber}",
                    $"Your payment of ${order.TotalAmount.Amount:0.00} succeeded. Our studios are preparing your items.",
                    $"تم تأكيد دفع مبلغ ${order.TotalAmount.Amount:0.00} بنجاح، وتعمل المتاجر الآن على تجهيز طلبك.",
                    NotificationCategory.Order,
                    "/orders",
                    now);
                await notifications.AddAsync(customerNote, token);
                notes.Add(customerNote);

                if (stores is not null)
                {
                    var allStores = (await stores.ListAllAsync(null, token)).ToDictionary(s => s.Id);
                    foreach (var sub in order.VendorOrders)
                    {
                        if (allStores.TryGetValue(sub.VendorStoreId, out var vs))
                        {
                            var vendorNote = UserNotification.Create(
                                vs.OwnerUserId,
                                $"New Paid Order · {sub.SubOrderNumber}",
                                $"طلب جديد مدفوع · {sub.SubOrderNumber}",
                                $"New order received worth ${sub.VendorNetAmount.Amount:0.00} net.",
                                $"وصلك طلب جديد مدفوع بصافي ربح ${sub.VendorNetAmount.Amount:0.00}.",
                                NotificationCategory.Order,
                                "/vendor",
                                now);
                            await notifications.AddAsync(vendorNote, token);
                            notes.Add(vendorNote);
                        }
                    }
                }
            }

            await reliability.AddOutboxMessageAsync(
                OutboxMessage.Create(
                    "OrderPaid",
                    JsonSerializer.Serialize(new { order.Id, order.OrderNumber, order.TotalAmount.Amount }),
                    now),
                token);

            await reliability.AddWebhookEventAsync(
                WebhookEvent.Create(provider, eventId, eventType, rawPayloadJson, now),
                token);

            await unitOfWork.SaveChangesAsync(token);
            return notes;
        }, ct);

        await NotifyOrderUpdatedAsync(order, realtimeNotifier, ct);
        foreach (var note in createdNotes)
        {
            await realtimeNotifier.NotifyUserNotificationAsync(note.UserId, note.Id, note.TitleEn, note.TitleAr, ct);
        }

        return new WebhookProcessResult(eventId, eventType, AlreadyProcessed: false);
    }

    public static async Task CancelFailedReservedOrderAsync(
        MasterOrder order,
        string provider,
        string eventId,
        string eventType,
        string rawPayloadJson,
        IReliabilityRepository reliability,
        IInventoryRepository inventories,
        IRealtimeNotifier realtimeNotifier,
        IUnitOfWork unitOfWork,
        DateTimeOffset now,
        CancellationToken ct,
        INotificationRepository? notifications = null)
    {
        UserNotification? failedNote = null;
        await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            order.Cancel(now);
            var reservations = await inventories.ListByMasterOrderAsync(order.Id, token);
            var invMap = (await inventories.GetByProductIdsAsync(reservations.Select(r => r.ProductId).ToList(), token))
                .ToDictionary(i => i.ProductId);

            foreach (var res in reservations.Where(r => r.Status == ReservationStatus.Active))
            {
                res.Release(now);
                if (invMap.TryGetValue(res.ProductId, out var inv))
                {
                    inv.ReleaseReservation(res.Quantity, now);
                }
            }

            if (notifications is not null)
            {
                failedNote = UserNotification.Create(
                    order.CustomerId,
                    $"Payment Not Completed · {order.OrderNumber}",
                    $"لم يكتمل الدفع · {order.OrderNumber}",
                    "Payment was declined or cancelled. Your items remain saved in your bag.",
                    "تعذر إتمام الدفع أو أُلغيت العملية. منتجاتك ما زالت محفوظة في السلة.",
                    NotificationCategory.Payment,
                    "/cart",
                    now);
                await notifications.AddAsync(failedNote, token);
            }

            await reliability.AddWebhookEventAsync(
                WebhookEvent.Create(provider, eventId, eventType, rawPayloadJson, now),
                token);

            await unitOfWork.SaveChangesAsync(token);
            return true;
        }, ct);

        await NotifyOrderUpdatedAsync(order, realtimeNotifier, ct);
        if (failedNote is not null)
        {
            await realtimeNotifier.NotifyUserNotificationAsync(order.CustomerId, failedNote.Id, failedNote.TitleEn, failedNote.TitleAr, ct);
        }
    }

    private static async Task NotifyOrderUpdatedAsync(
        MasterOrder order,
        IRealtimeNotifier realtimeNotifier,
        CancellationToken ct)
    {
        await realtimeNotifier.NotifyMasterOrderUpdatedAsync(
            order.CustomerId,
            order.Id,
            order.OrderNumber,
            order.Status,
            ct);

        foreach (var sub in order.VendorOrders)
        {
            await realtimeNotifier.NotifyVendorOrderUpdatedAsync(
                order.CustomerId,
                sub.VendorStoreId,
                sub.Id,
                sub.SubOrderNumber,
                sub.Status,
                ct);
        }
    }
}

public sealed record SimulateOrderPaymentCommand(
    Guid MasterOrderId,
    bool Succeeded = true) : ICommand<WebhookProcessResult>;

internal sealed class SimulateOrderPaymentHandler(
    ICurrentUserService currentUser,
    IDemoAuthOptions demoOptions,
    IOrderRepository orders,
    IStripeGateway stripeGateway,
    ICommandHandler<ProcessStripeWebhookCommand, WebhookProcessResult> stripeWebhookHandler,
    IPlatformSettingRepository? settings = null)
    : ICommandHandler<SimulateOrderPaymentCommand, WebhookProcessResult>
{
    public async Task<WebhookProcessResult> HandleAsync(SimulateOrderPaymentCommand command, CancellationToken ct)
    {
        currentUser.RequireRole(UserRole.Customer);
        var customerId = currentUser.RequireUserId();

        var platformCfg = settings is not null ? await settings.GetAsync(ct) : null;
        if (!demoOptions.Enabled || platformCfg is { CardSandboxEnabled: false })
        {
            throw new ForbiddenAppException("SIMULATION_DISABLED", "Payment simulation is disabled in this environment.");
        }

        var order = await orders.GetByIdAsync(command.MasterOrderId, ct)
            ?? throw new NotFoundAppException("ORDER_NOT_FOUND", "Order was not found.");

        if (order.CustomerId != customerId)
        {
            throw new ForbiddenAppException("ORDER_OWNERSHIP_DENIED", "You can only simulate payment for your own orders.");
        }

        if (string.IsNullOrWhiteSpace(order.StripePaymentIntentId) ||
            !order.StripePaymentIntentId.StartsWith("pi_sim_", StringComparison.Ordinal))
        {
            throw new DomainRuleViolationException("NOT_SIMULATED_PAYMENT", "This order does not use a local simulated payment intent.");
        }

        var eventType = command.Succeeded ? "payment_intent.succeeded" : "payment_intent.payment_failed";
        var payload = JsonSerializer.Serialize(new
        {
            id = $"evt_sim_{Guid.NewGuid():N}",
            type = eventType,
            paymentIntentId = order.StripePaymentIntentId
        });

        var signature = stripeGateway.TryCreateSimulatedWebhookSignature(payload)
            ?? throw new ForbiddenAppException("SIMULATION_DISABLED", "Live Stripe mode is active; simulation is disabled.");

        return await stripeWebhookHandler.HandleAsync(new ProcessStripeWebhookCommand(payload, signature), ct);
    }
}

public sealed record ReleaseExpiredReservationsCommand : ICommand<int>;

internal sealed class ReleaseExpiredReservationsHandler(
    IInventoryRepository inventories,
    IOrderRepository orders,
    IUnitOfWork unitOfWork,
    IClock clock,
    IRealtimeNotifier? realtimeNotifier = null,
    IDistributedLockService? lockService = null) : ICommandHandler<ReleaseExpiredReservationsCommand, int>
{
    public async Task<int> HandleAsync(ReleaseExpiredReservationsCommand command, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var expired = await inventories.ListExpiredActiveAsync(now, ct);
        if (expired.Count == 0) return 0;

        var releasedCount = 0;
        var cancelledOrders = new List<(Guid CustomerId, Guid OrderId, string OrderNumber, MasterOrderStatus Status)>();

        foreach (var group in expired.GroupBy(r => r.MasterOrderId).OrderBy(g => g.Key))
        {
            // Skip orders actively being settled by a concurrent webhook/cancellation.
            IAsyncDisposable? orderLock = null;
            if (lockService is not null)
            {
                orderLock = await lockService.TryAcquireAsync($"order-lifecycle:{group.Key:N}", TimeSpan.FromSeconds(5), ct);
                if (orderLock is null) continue;
            }

            try
            {
                var orderReleased = await unitOfWork.ExecuteInTransactionAsync(async token =>
                {
                    var order = await orders.GetByIdAsync(group.Key, token);
                    var currentReservations = await inventories.ListByMasterOrderAsync(group.Key, token);
                    var activeExpired = currentReservations
                        .Where(r => r.Status == ReservationStatus.Active && r.IsExpiredAt(now))
                        .ToList();

                    if (activeExpired.Count == 0)
                    {
                        return 0;
                    }

                    if (order is not null && (order.Status == MasterOrderStatus.Pending || order.Status == MasterOrderStatus.Reserved))
                    {
                        order.Cancel(now);
                        cancelledOrders.Add((order.CustomerId, order.Id, order.OrderNumber, order.Status));
                    }

                    var invMap = (await inventories.GetByProductIdsAsync(activeExpired.Select(r => r.ProductId).Distinct().ToList(), token))
                        .ToDictionary(i => i.ProductId);

                    var count = 0;
                    foreach (var res in activeExpired)
                    {
                        res.Expire(now);
                        if (invMap.TryGetValue(res.ProductId, out var inv))
                        {
                            inv.ReleaseReservation(res.Quantity, now);
                        }
                        count++;
                    }

                    await unitOfWork.SaveChangesAsync(token);
                    return count;
                }, ct);

                releasedCount += orderReleased;
            }
            finally
            {
                if (orderLock is not null)
                {
                    await orderLock.DisposeAsync();
                }
            }
        }

        if (realtimeNotifier is not null && releasedCount > 0)
        {
            foreach (var co in cancelledOrders)
            {
                await realtimeNotifier.NotifyMasterOrderUpdatedAsync(co.CustomerId, co.OrderId, co.OrderNumber, co.Status, ct);
            }
            await realtimeNotifier.NotifyCatalogUpdatedAsync("reservations-expired", null, ct);
        }

        return releasedCount;
    }
}

public sealed record GetMyOrdersQuery : IQuery<IReadOnlyList<MasterOrderDto>>;

internal sealed class GetMyOrdersHandler(
    ICurrentUserService currentUser,
    IOrderRepository orders,
    IVendorStoreRepository stores) : IQueryHandler<GetMyOrdersQuery, IReadOnlyList<MasterOrderDto>>
{
    public async Task<IReadOnlyList<MasterOrderDto>> HandleAsync(GetMyOrdersQuery query, CancellationToken ct)
    {
        currentUser.RequireRole(UserRole.Customer);
        var customerId = currentUser.RequireUserId();

        var customerOrders = await orders.ListByCustomerAsync(customerId, ct);
        var storeMap = (await stores.ListAllAsync(null, ct)).ToDictionary(s => s.Id);
        return customerOrders.Select(o => OrderMapper.Map(o, storeMap)).ToList();
    }
}

public sealed record RefundDecisionRequest(bool Approve, string? Note = null);

public sealed record RequestVendorOrderRefundCommand(Guid VendorOrderId, string? Reason = null) : ICommand<MasterOrderDto>;

public sealed record ReviewVendorOrderRefundCommand(Guid VendorOrderId, bool Approve, string? Note = null) : ICommand<MasterOrderDto>;

internal static class RefundExecutionHelper
{
    public static async Task<MasterOrderDto> ExecuteImmediateRefundSettlementAsync(
        MasterOrder order,
        VendorOrder subOrder,
        bool shouldRestock,
        decimal refundableCustomerAmount,
        DateTimeOffset now,
        IVendorStoreRepository stores,
        IInventoryRepository inventories,
        ILedgerRepository ledger,
        IReliabilityRepository reliability,
        IStripeGateway stripeGateway,
        IPaymobGateway? paymobGateway,
        INotificationRepository? notifications,
        IRealtimeNotifier realtimeNotifier,
        IUnitOfWork unitOfWork,
        CancellationToken ct)
    {
        string refundRef;
        if (!string.IsNullOrWhiteSpace(order.StripePaymentIntentId) &&
            order.StripePaymentIntentId.StartsWith("paymob:", StringComparison.OrdinalIgnoreCase))
        {
            var parts = order.StripePaymentIntentId.Split(':', StringSplitOptions.RemoveEmptyEntries);
            var txnId = parts.Length >= 3 ? parts[2] : (parts.Length >= 2 ? parts[1] : order.OrderNumber);
            refundRef = paymobGateway is not null && paymobGateway.IsConfigured
                ? await paymobGateway.RefundTransactionAsync(txnId, refundableCustomerAmount, ct)
                : $"re_paymob_local_{subOrder.Id:N}";
        }
        else if (!string.IsNullOrWhiteSpace(order.StripePaymentIntentId))
        {
            refundRef = await stripeGateway.RefundPaymentAsync(
                order.StripePaymentIntentId,
                refundableCustomerAmount,
                subOrder.SubtotalAmount.Currency,
                $"refund:{subOrder.Id}",
                ct);
        }
        else
        {
            refundRef = $"re_local_{subOrder.Id:N}";
        }

        var storeMap = (await stores.ListAllAsync(null, ct)).ToDictionary(s => s.Id);
        var refundNotes = await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            if (shouldRestock)
            {
                var invMap = (await inventories.GetByProductIdsAsync(subOrder.Items.Select(i => i.ProductId).Distinct().ToList(), token))
                    .ToDictionary(i => i.ProductId);
                foreach (var item in subOrder.Items)
                {
                    if (invMap.TryGetValue(item.ProductId, out var inv))
                    {
                        inv.Restock(item.Quantity, now);
                    }
                }
            }

            var reversalEntries = LedgerEntry.CreateRefundReversalEntries(subOrder, refundRef, now);
            await ledger.AddRangeAsync(reversalEntries, token);
            await reliability.AddOutboxMessageAsync(
                OutboxMessage.Create(
                    "VendorOrderRefunded",
                    JsonSerializer.Serialize(new { MasterOrderId = order.Id, VendorOrderId = subOrder.Id, subOrder.SubOrderNumber, RefundedCustomerAmount = refundableCustomerAmount, refundRef }),
                    now),
                token);

            var notes = new List<UserNotification>();
            if (notifications is not null)
            {
                var custNote = UserNotification.Create(
                    order.CustomerId,
                    $"Refund Issued · {subOrder.SubOrderNumber}",
                    $"تم تنفيذ الاسترداد · {subOrder.SubOrderNumber}",
                    $"A refund of ${refundableCustomerAmount:0.00} has been processed (Ref: {refundRef}).",
                    $"تم استرداد مبلغ ${refundableCustomerAmount:0.00} بنجاح (المرجع: {refundRef}).",
                    NotificationCategory.Payment,
                    "/orders",
                    now);
                await notifications.AddAsync(custNote, token);
                notes.Add(custNote);

                if (storeMap.TryGetValue(subOrder.VendorStoreId, out var vs))
                {
                    var vendNote = UserNotification.Create(
                        vs.OwnerUserId,
                        $"Sub-Order Refunded · {subOrder.SubOrderNumber}",
                        $"استرداد طلب فرعي · {subOrder.SubOrderNumber}",
                        $"Sub-order {subOrder.SubOrderNumber} (${subOrder.SubtotalAmount.Amount:0.00}) was refunded and reversed in your ledger.",
                        $"تم استرداد الطلب الفرعي {subOrder.SubOrderNumber} بمبلغ ${subOrder.SubtotalAmount.Amount:0.00} وعكس القيد في دفتر الأرباح.",
                        NotificationCategory.Payment,
                        "/vendor",
                        now);
                    await notifications.AddAsync(vendNote, token);
                    notes.Add(vendNote);
                }
            }

            await unitOfWork.SaveChangesAsync(token);
            return notes;
        }, ct);

        await realtimeNotifier.NotifyVendorOrderUpdatedAsync(
            order.CustomerId,
            subOrder.VendorStoreId,
            subOrder.Id,
            subOrder.SubOrderNumber,
            subOrder.Status,
            ct);

        await realtimeNotifier.NotifyMasterOrderUpdatedAsync(
            order.CustomerId,
            order.Id,
            order.OrderNumber,
            order.Status,
            ct);

        foreach (var note in refundNotes)
        {
            await realtimeNotifier.NotifyUserNotificationAsync(note.UserId, note.Id, note.TitleEn, note.TitleAr, ct);
        }

        return OrderMapper.Map(order, storeMap);
    }
}

internal sealed class RequestVendorOrderRefundHandler(
    ICurrentUserService currentUser,
    IOrderRepository orders,
    IVendorStoreRepository stores,
    IInventoryRepository inventories,
    ILedgerRepository ledger,
    IReliabilityRepository reliability,
    IStripeGateway stripeGateway,
    IRealtimeNotifier realtimeNotifier,
    IUnitOfWork unitOfWork,
    IClock clock,
    IPaymobGateway? paymobGateway = null,
    INotificationRepository? notifications = null,
    IUserRepository? users = null,
    IDistributedLockService? lockService = null) : ICommandHandler<RequestVendorOrderRefundCommand, MasterOrderDto>
{
    public async Task<MasterOrderDto> HandleAsync(RequestVendorOrderRefundCommand command, CancellationToken ct)
    {
        currentUser.RequireRole(UserRole.Customer, UserRole.Admin);
        var actorId = currentUser.RequireUserId();

        var order = await orders.GetByVendorOrderIdAsync(command.VendorOrderId, ct)
            ?? throw new NotFoundAppException("VENDOR_ORDER_NOT_FOUND", "Order was not found.");

        if (currentUser.Role == UserRole.Customer && order.CustomerId != actorId)
        {
            throw new ForbiddenAppException("ORDER_OWNERSHIP_DENIED", "You can only refund your own orders.");
        }

        await using var orderLock = await OrderLifecycleLock.AcquireAsync(lockService, order.Id, ct);
        order = await orders.GetByVendorOrderIdAsync(command.VendorOrderId, ct)
            ?? throw new NotFoundAppException("VENDOR_ORDER_NOT_FOUND", "Order was not found.");

        var targetSub = order.VendorOrders.FirstOrDefault(v => v.Id == command.VendorOrderId)
            ?? throw new NotFoundAppException("VENDOR_ORDER_NOT_FOUND", "Vendor sub-order not found.");

        var now = clock.UtcNow;

        // Post-fulfillment orders (Shipped / Delivered) require Vendor or Admin approval before refunding.
        if (currentUser.Role == UserRole.Customer &&
            targetSub.Status is VendorOrderStatus.Shipped or VendorOrderStatus.Delivered)
        {
            var pendingSub = order.SubmitVendorOrderRefundRequest(command.VendorOrderId, command.Reason, now);
            var storeMap = (await stores.ListAllAsync(null, ct)).ToDictionary(s => s.Id);
            var reasonSuffixEn = string.IsNullOrWhiteSpace(pendingSub.RefundReason) ? string.Empty : $" Reason: {pendingSub.RefundReason}";
            var reasonSuffixAr = string.IsNullOrWhiteSpace(pendingSub.RefundReason) ? string.Empty : $" السبب: {pendingSub.RefundReason}";

            var createdNotes = new List<UserNotification>();
            await unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                await reliability.AddOutboxMessageAsync(
                    OutboxMessage.Create(
                        "VendorOrderRefundRequested",
                        JsonSerializer.Serialize(new { MasterOrderId = order.Id, VendorOrderId = pendingSub.Id, pendingSub.SubOrderNumber, pendingSub.RefundReason }),
                        now),
                    token);

                if (notifications is not null)
                {
                    var custNote = UserNotification.Create(
                        order.CustomerId,
                        $"Refund Request Sent · {pendingSub.SubOrderNumber}",
                        $"تم إرسال طلب الاسترداد · {pendingSub.SubOrderNumber}",
                        $"Your refund request for shipped/prepared sub-order {pendingSub.SubOrderNumber} is awaiting vendor or admin approval.{reasonSuffixEn}",
                        $"طلب الاسترداد للطلب الفرعي {pendingSub.SubOrderNumber} بانتظار موافقة التاجر أو الإدارة.{reasonSuffixAr}",
                        NotificationCategory.Payment,
                        "/orders",
                        now);
                    await notifications.AddAsync(custNote, token);
                    createdNotes.Add(custNote);

                    if (storeMap.TryGetValue(pendingSub.VendorStoreId, out var vs))
                    {
                        var vendNote = UserNotification.Create(
                            vs.OwnerUserId,
                            $"Refund Approval Needed · {pendingSub.SubOrderNumber}",
                            $"مطلوب موافقة استرداد · {pendingSub.SubOrderNumber}",
                            $"Customer requested a refund on {pendingSub.SubOrderNumber} (${pendingSub.SubtotalAmount.Amount:0.00}).{reasonSuffixEn}",
                            $"طلب المستهلك استرداد الطلب {pendingSub.SubOrderNumber} بمبلغ ${pendingSub.SubtotalAmount.Amount:0.00}.{reasonSuffixAr}",
                            NotificationCategory.Payment,
                            "/vendor",
                            now);
                        await notifications.AddAsync(vendNote, token);
                        createdNotes.Add(vendNote);
                    }

                    if (users is not null)
                    {
                        var admins = (await users.ListAllAsync(token)).Where(u => u.IsActive && u.Role == UserRole.Admin);
                        foreach (var adminUser in admins)
                        {
                            var admNote = UserNotification.Create(
                                adminUser.Id,
                                $"Refund Approval Needed · {pendingSub.SubOrderNumber}",
                                $"مطلوب مراجعة استرداد · {pendingSub.SubOrderNumber}",
                                $"Refund review pending on {pendingSub.SubOrderNumber} (${pendingSub.SubtotalAmount.Amount:0.00}).{reasonSuffixEn}",
                                $"طلب استرداد بانتظار المراجعة للطلب {pendingSub.SubOrderNumber} بمبلغ ${pendingSub.SubtotalAmount.Amount:0.00}.{reasonSuffixAr}",
                                NotificationCategory.Payment,
                                "/admin",
                                now);
                            await notifications.AddAsync(admNote, token);
                            createdNotes.Add(admNote);
                        }
                    }
                }

                await unitOfWork.SaveChangesAsync(token);
                return true;
            }, ct);

            await realtimeNotifier.NotifyVendorOrderUpdatedAsync(
                order.CustomerId,
                pendingSub.VendorStoreId,
                pendingSub.Id,
                pendingSub.SubOrderNumber,
                pendingSub.Status,
                ct);

            await realtimeNotifier.NotifyMasterOrderUpdatedAsync(
                order.CustomerId,
                order.Id,
                order.OrderNumber,
                order.Status,
                ct);

            foreach (var note in createdNotes)
            {
                await realtimeNotifier.NotifyUserNotificationAsync(note.UserId, note.Id, note.TitleEn, note.TitleAr, ct);
            }

            return OrderMapper.Map(order, storeMap);
        }

        // Pre-shipment (Paid / Processing) or Admin override: immediate refund without waiting for approval.
        var shouldRestock = targetSub.Status is VendorOrderStatus.Paid or VendorOrderStatus.Processing;
        var refundableCustomerAmount = order.CalculateRefundableCustomerAmount(command.VendorOrderId);
        var subOrder = order.RefundVendorOrder(command.VendorOrderId, now, command.Reason);

        return await RefundExecutionHelper.ExecuteImmediateRefundSettlementAsync(
            order,
            subOrder,
            shouldRestock,
            refundableCustomerAmount,
            now,
            stores,
            inventories,
            ledger,
            reliability,
            stripeGateway,
            paymobGateway,
            notifications,
            realtimeNotifier,
            unitOfWork,
            ct);
    }
}

internal sealed class ReviewVendorOrderRefundHandler(
    ICurrentUserService currentUser,
    IOrderRepository orders,
    IVendorStoreRepository stores,
    IInventoryRepository inventories,
    ILedgerRepository ledger,
    IReliabilityRepository reliability,
    IStripeGateway stripeGateway,
    IRealtimeNotifier realtimeNotifier,
    IUnitOfWork unitOfWork,
    IClock clock,
    IPaymobGateway? paymobGateway = null,
    INotificationRepository? notifications = null,
    IDistributedLockService? lockService = null) : ICommandHandler<ReviewVendorOrderRefundCommand, MasterOrderDto>
{
    public async Task<MasterOrderDto> HandleAsync(ReviewVendorOrderRefundCommand command, CancellationToken ct)
    {
        currentUser.RequireRole(UserRole.Vendor, UserRole.Admin);

        var order = await orders.GetByVendorOrderIdAsync(command.VendorOrderId, ct)
            ?? throw new NotFoundAppException("VENDOR_ORDER_NOT_FOUND", "Order was not found.");

        await using var orderLock = await OrderLifecycleLock.AcquireAsync(lockService, order.Id, ct);
        order = await orders.GetByVendorOrderIdAsync(command.VendorOrderId, ct)
            ?? throw new NotFoundAppException("VENDOR_ORDER_NOT_FOUND", "Order was not found.");

        var targetSub = order.VendorOrders.FirstOrDefault(v => v.Id == command.VendorOrderId)
            ?? throw new NotFoundAppException("VENDOR_ORDER_NOT_FOUND", "Vendor sub-order not found.");

        if (currentUser.Role == UserRole.Vendor)
        {
            var vendorStoreId = currentUser.RequireVendorStoreId();
            if (targetSub.VendorStoreId != vendorStoreId)
            {
                throw new ForbiddenAppException(
                    "VENDOR_OWNERSHIP_DENIED",
                    $"Sub-order '{targetSub.SubOrderNumber}' does not belong to vendor '{vendorStoreId}'.");
            }
        }

        var now = clock.UtcNow;
        var shouldRestock = targetSub.Status is VendorOrderStatus.Paid or VendorOrderStatus.Processing;
        var refundableCustomerAmount = command.Approve ? order.CalculateRefundableCustomerAmount(command.VendorOrderId) : 0m;
        var subOrder = order.ReviewVendorOrderRefund(command.VendorOrderId, command.Approve, command.Note, now);

        if (command.Approve)
        {
            return await RefundExecutionHelper.ExecuteImmediateRefundSettlementAsync(
                order,
                subOrder,
                shouldRestock,
                refundableCustomerAmount,
                now,
                stores,
                inventories,
                ledger,
                reliability,
                stripeGateway,
                paymobGateway,
                notifications,
                realtimeNotifier,
                unitOfWork,
                ct);
        }

        var storeMap = (await stores.ListAllAsync(null, ct)).ToDictionary(s => s.Id);
        var noteTextEn = string.IsNullOrWhiteSpace(subOrder.RefundReviewNote) ? string.Empty : $" Note: {subOrder.RefundReviewNote}";
        var noteTextAr = string.IsNullOrWhiteSpace(subOrder.RefundReviewNote) ? string.Empty : $" ملاحظة: {subOrder.RefundReviewNote}";

        UserNotification? customerNote = null;
        await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            await reliability.AddOutboxMessageAsync(
                OutboxMessage.Create(
                    "VendorOrderRefundRejected",
                    JsonSerializer.Serialize(new { MasterOrderId = order.Id, VendorOrderId = subOrder.Id, subOrder.SubOrderNumber, subOrder.RefundReviewNote }),
                    now),
                token);

            if (notifications is not null)
            {
                customerNote = UserNotification.Create(
                    order.CustomerId,
                    $"Refund Request Declined · {subOrder.SubOrderNumber}",
                    $"تم رفض طلب الاسترداد · {subOrder.SubOrderNumber}",
                    $"Your refund request for sub-order {subOrder.SubOrderNumber} was declined.{noteTextEn}",
                    $"تم رفض طلب الاسترداد للطلب الفرعي {subOrder.SubOrderNumber}.{noteTextAr}",
                    NotificationCategory.Payment,
                    "/orders",
                    now);
                await notifications.AddAsync(customerNote, token);
            }

            await unitOfWork.SaveChangesAsync(token);
            return true;
        }, ct);

        await realtimeNotifier.NotifyVendorOrderUpdatedAsync(
            order.CustomerId,
            subOrder.VendorStoreId,
            subOrder.Id,
            subOrder.SubOrderNumber,
            subOrder.Status,
            ct);

        await realtimeNotifier.NotifyMasterOrderUpdatedAsync(
            order.CustomerId,
            order.Id,
            order.OrderNumber,
            order.Status,
            ct);

        if (customerNote is not null)
        {
            await realtimeNotifier.NotifyUserNotificationAsync(customerNote.UserId, customerNote.Id, customerNote.TitleEn, customerNote.TitleAr, ct);
        }

        return OrderMapper.Map(order, storeMap);
    }
}

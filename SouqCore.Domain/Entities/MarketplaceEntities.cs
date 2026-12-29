using SouqCore.Domain.Common;
using SouqCore.Domain.Enums;
using SouqCore.Domain.ValueObjects;

namespace SouqCore.Domain.Entities;

/// <summary>
/// Saved shipping address belonging to a marketplace customer.
/// </summary>
public sealed class CustomerAddress : Entity
{
    public Guid UserId { get; private set; }
    public string Label { get; private set; } = string.Empty;
    public string RecipientName { get; private set; } = string.Empty;
    public string Phone { get; private set; } = string.Empty;
    public string City { get; private set; } = string.Empty;
    public string StreetAddress { get; private set; } = string.Empty;
    public string? PostalCode { get; private set; }
    public bool IsDefault { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }

    private CustomerAddress() { }

    public static CustomerAddress Create(
        Guid userId,
        string label,
        string recipientName,
        string phone,
        string city,
        string streetAddress,
        string? postalCode,
        bool isDefault,
        DateTimeOffset utcNow)
    {
        if (userId == Guid.Empty)
            throw new DomainRuleViolationException("USER_REQUIRED", "UserId is required.");
        if (string.IsNullOrWhiteSpace(city) || string.IsNullOrWhiteSpace(streetAddress))
            throw new DomainRuleViolationException("SHIPPING_REQUIRED", "City and street address are required.");

        return new CustomerAddress
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Label = string.IsNullOrWhiteSpace(label) ? "Home" : label.Trim(),
            RecipientName = string.IsNullOrWhiteSpace(recipientName) ? "Customer" : recipientName.Trim(),
            Phone = phone?.Trim() ?? string.Empty,
            City = city.Trim(),
            StreetAddress = streetAddress.Trim(),
            PostalCode = string.IsNullOrWhiteSpace(postalCode) ? null : postalCode.Trim(),
            IsDefault = isDefault,
            CreatedAtUtc = utcNow
        };
    }

    public void Update(
        string label,
        string recipientName,
        string phone,
        string city,
        string streetAddress,
        string? postalCode,
        bool isDefault)
    {
        if (string.IsNullOrWhiteSpace(city) || string.IsNullOrWhiteSpace(streetAddress))
            throw new DomainRuleViolationException("SHIPPING_REQUIRED", "City and street address are required.");

        Label = string.IsNullOrWhiteSpace(label) ? "Home" : label.Trim();
        RecipientName = string.IsNullOrWhiteSpace(recipientName) ? RecipientName : recipientName.Trim();
        Phone = phone?.Trim() ?? string.Empty;
        City = city.Trim();
        StreetAddress = streetAddress.Trim();
        PostalCode = string.IsNullOrWhiteSpace(postalCode) ? null : postalCode.Trim();
        IsDefault = isDefault;
    }

    public void SetDefault(bool isDefault) => IsDefault = isDefault;
}

/// <summary>
/// Saved product in a customer's personal wishlist.
/// </summary>
public sealed class WishlistItem : Entity
{
    public Guid UserId { get; private set; }
    public Guid ProductId { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }

    private WishlistItem() { }

    public static WishlistItem Create(Guid userId, Guid productId, DateTimeOffset utcNow) => new()
    {
        Id = Guid.NewGuid(),
        UserId = userId,
        ProductId = productId,
        CreatedAtUtc = utcNow
    };
}

/// <summary>
/// Customer product review and rating.
/// </summary>
public sealed class ProductReview : Entity
{
    public Guid ProductId { get; private set; }
    public Guid CustomerId { get; private set; }
    public string AuthorName { get; private set; } = string.Empty;
    public int Rating { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string Comment { get; private set; } = string.Empty;
    public bool IsVerifiedPurchase { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }

    private ProductReview() { }

    public static ProductReview Create(
        Guid productId,
        Guid customerId,
        string authorName,
        int rating,
        string title,
        string comment,
        bool isVerifiedPurchase,
        DateTimeOffset utcNow)
    {
        if (rating is < 1 or > 5)
            throw new DomainRuleViolationException("REVIEW_RATING_INVALID", "Rating must be between 1 and 5 stars.");
        if (string.IsNullOrWhiteSpace(comment))
            throw new DomainRuleViolationException("REVIEW_COMMENT_REQUIRED", "Review comment is required.");

        return new ProductReview
        {
            Id = Guid.NewGuid(),
            ProductId = productId,
            CustomerId = customerId,
            AuthorName = string.IsNullOrWhiteSpace(authorName) ? "Customer" : authorName.Trim(),
            Rating = rating,
            Title = string.IsNullOrWhiteSpace(title) ? "Customer Review" : title.Trim(),
            Comment = comment.Trim(),
            IsVerifiedPurchase = isVerifiedPurchase,
            CreatedAtUtc = utcNow
        };
    }

    public void Update(int rating, string title, string comment, bool isVerifiedPurchase)
    {
        if (rating is < 1 or > 5)
            throw new DomainRuleViolationException("REVIEW_RATING_INVALID", "Rating must be between 1 and 5 stars.");
        if (string.IsNullOrWhiteSpace(comment))
            throw new DomainRuleViolationException("REVIEW_COMMENT_REQUIRED", "Review comment is required.");

        Rating = rating;
        Title = string.IsNullOrWhiteSpace(title) ? Title : title.Trim();
        Comment = comment.Trim();
        IsVerifiedPurchase = IsVerifiedPurchase || isVerifiedPurchase;
    }
}

/// <summary>
/// Persistent bilingual user notification surfaced in the live notification center.
/// </summary>
public sealed class UserNotification : Entity
{
    public Guid UserId { get; private set; }
    public string TitleEn { get; private set; } = string.Empty;
    public string TitleAr { get; private set; } = string.Empty;
    public string MessageEn { get; private set; } = string.Empty;
    public string MessageAr { get; private set; } = string.Empty;
    public NotificationCategory Category { get; private set; }
    public string? ActionUrl { get; private set; }
    public bool IsRead { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset? ReadAtUtc { get; private set; }

    private UserNotification() { }

    public static UserNotification Create(
        Guid userId,
        string titleEn,
        string titleAr,
        string messageEn,
        string messageAr,
        NotificationCategory category,
        string? actionUrl,
        DateTimeOffset utcNow) => new()
    {
        Id = Guid.NewGuid(),
        UserId = userId,
        TitleEn = titleEn.Trim(),
        TitleAr = titleAr.Trim(),
        MessageEn = messageEn.Trim(),
        MessageAr = messageAr.Trim(),
        Category = category,
        ActionUrl = string.IsNullOrWhiteSpace(actionUrl) ? null : actionUrl.Trim(),
        IsRead = false,
        CreatedAtUtc = utcNow
    };

    public void MarkRead(DateTimeOffset utcNow)
    {
        if (IsRead) return;
        IsRead = true;
        ReadAtUtc = utcNow;
    }
}

/// <summary>
/// Promotional coupon code supporting percentage or fixed USD discounts with minimum basket and expiry controls.
/// </summary>
public sealed class Coupon : Entity
{
    public string Code { get; private set; } = string.Empty;
    public CouponDiscountType DiscountType { get; private set; }
    public decimal DiscountValue { get; private set; }
    public decimal MinimumOrderAmount { get; private set; }
    public int MaxUses { get; private set; }
    public int TimesUsed { get; private set; }
    public bool IsActive { get; private set; } = true;
    public DateTimeOffset? ExpiresAtUtc { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }

    private Coupon() { }

    public static Coupon Create(
        string code,
        CouponDiscountType discountType,
        decimal discountValue,
        decimal minimumOrderAmount,
        int maxUses,
        DateTimeOffset? expiresAtUtc,
        DateTimeOffset utcNow)
    {
        if (string.IsNullOrWhiteSpace(code))
            throw new DomainRuleViolationException("COUPON_CODE_REQUIRED", "Coupon code is required.");
        if (discountValue <= 0m)
            throw new DomainRuleViolationException("COUPON_VALUE_INVALID", "Discount value must be positive.");
        if (discountType == CouponDiscountType.Percentage && discountValue > 80m)
            throw new DomainRuleViolationException("COUPON_PCT_INVALID", "Percentage discount cannot exceed 80%.");

        return new Coupon
        {
            Id = Guid.NewGuid(),
            Code = code.Trim().ToUpperInvariant(),
            DiscountType = discountType,
            DiscountValue = discountValue,
            MinimumOrderAmount = Math.Max(0m, minimumOrderAmount),
            MaxUses = Math.Max(1, maxUses),
            TimesUsed = 0,
            IsActive = true,
            ExpiresAtUtc = expiresAtUtc,
            CreatedAtUtc = utcNow
        };
    }

    public decimal CalculateDiscountUsd(decimal subtotalUsd, DateTimeOffset utcNow)
    {
        if (!IsActive)
            throw new DomainRuleViolationException("COUPON_INACTIVE", $"Promo code '{Code}' is no longer active.");
        if (ExpiresAtUtc.HasValue && ExpiresAtUtc.Value <= utcNow)
            throw new DomainRuleViolationException("COUPON_EXPIRED", $"Promo code '{Code}' has expired.");
        if (TimesUsed >= MaxUses)
            throw new DomainRuleViolationException("COUPON_LIMIT_REACHED", $"Promo code '{Code}' has reached its usage limit.");
        if (subtotalUsd < MinimumOrderAmount)
            throw new DomainRuleViolationException("COUPON_MINIMUM_NOT_MET", $"Promo code '{Code}' requires a minimum order of ${MinimumOrderAmount:0.00}.");

        var discount = DiscountType == CouponDiscountType.Percentage
            ? Money.Of(subtotalUsd * (DiscountValue / 100m), "USD").Amount
            : Money.Of(DiscountValue, "USD").Amount;

        // Keep at least $1 payable so payment processors never see a zero charge
        return Math.Min(discount, Math.Max(0m, subtotalUsd - 1m));
    }

    public void Redeem() => TimesUsed++;
    public void ToggleActive(bool active) => IsActive = active;
}

/// <summary>
/// Singleton-style platform settings controlled by Marketplace Admin.
/// </summary>
public sealed class PlatformSetting : Entity
{
    public decimal DefaultCommissionRate { get; private set; } = 0.10m;
    public int ReservationTimeoutMinutes { get; private set; } = 15;
    public decimal UsdToEgpRate { get; private set; } = 50.00m;
    public string SupportEmail { get; private set; } = "concierge@souqcore.com";
    public string AnnouncementEn { get; private set; } = string.Empty;
    public string AnnouncementAr { get; private set; } = string.Empty;
    public bool AnnouncementEnabled { get; private set; }
    public bool MaintenanceModeEnabled { get; private set; }
    public bool RegistrationOpen { get; private set; } = true;
    public bool ReviewsEnabled { get; private set; } = true;
    public bool PromoCodesEnabled { get; private set; } = true;
    public bool PaymobCheckoutEnabled { get; private set; } = true;
    public bool CardSandboxEnabled { get; private set; } = true;
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    private PlatformSetting() { }

    public static PlatformSetting CreateDefault(DateTimeOffset utcNow) => new()
    {
        Id = Guid.Parse("11111111-1111-1111-1111-111111111111"),
        DefaultCommissionRate = 0.10m,
        ReservationTimeoutMinutes = 15,
        UsdToEgpRate = 50.00m,
        SupportEmail = "concierge@souqcore.com",
        AnnouncementEn = "Complimentary express shipping on orders over $150 · Use WELCOME10 for 10% off.",
        AnnouncementAr = "شحن سريع مجاني للطلبات فوق $150 · استخدم كود WELCOME10 لخصم 10%.",
        AnnouncementEnabled = true,
        MaintenanceModeEnabled = false,
        RegistrationOpen = true,
        ReviewsEnabled = true,
        PromoCodesEnabled = true,
        PaymobCheckoutEnabled = true,
        CardSandboxEnabled = true,
        UpdatedAtUtc = utcNow
    };

    public void UpdateRuntimeSwitches(
        bool maintenanceModeEnabled,
        bool registrationOpen,
        bool reviewsEnabled,
        bool promoCodesEnabled,
        bool paymobCheckoutEnabled,
        bool cardSandboxEnabled,
        bool announcementEnabled,
        DateTimeOffset utcNow)
    {
        MaintenanceModeEnabled = maintenanceModeEnabled;
        RegistrationOpen = registrationOpen;
        ReviewsEnabled = reviewsEnabled;
        PromoCodesEnabled = promoCodesEnabled;
        PaymobCheckoutEnabled = paymobCheckoutEnabled;
        CardSandboxEnabled = cardSandboxEnabled;
        AnnouncementEnabled = announcementEnabled;
        UpdatedAtUtc = utcNow;
    }

    public void Update(
        decimal defaultCommissionRate,
        int reservationTimeoutMinutes,
        decimal usdToEgpRate,
        string supportEmail,
        string announcementEn,
        string announcementAr,
        bool announcementEnabled,
        DateTimeOffset utcNow)
    {
        if (defaultCommissionRate is < 0m or > 0.50m)
            throw new DomainRuleViolationException("COMMISSION_OUT_OF_RANGE", "Commission rate must be between 0% and 50%.");
        if (reservationTimeoutMinutes is < 5 or > 120)
            throw new DomainRuleViolationException("TIMEOUT_INVALID", "Reservation timeout must be between 5 and 120 minutes.");
        if (usdToEgpRate <= 0m)
            throw new DomainRuleViolationException("RATE_INVALID", "Exchange rate must be positive.");

        DefaultCommissionRate = defaultCommissionRate;
        ReservationTimeoutMinutes = reservationTimeoutMinutes;
        UsdToEgpRate = usdToEgpRate;
        SupportEmail = string.IsNullOrWhiteSpace(supportEmail) ? "concierge@souqcore.com" : supportEmail.Trim();
        AnnouncementEn = announcementEn?.Trim() ?? string.Empty;
        AnnouncementAr = announcementAr?.Trim() ?? string.Empty;
        AnnouncementEnabled = announcementEnabled;
        UpdatedAtUtc = utcNow;
    }
}

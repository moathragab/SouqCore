using SouqCore.Domain.Common;
using SouqCore.Domain.Enums;
using SouqCore.Domain.ValueObjects;

namespace SouqCore.Domain.Entities;

/// <summary>
/// Multi-tenant vendor storefront with approval lifecycle, operational policies, and platform commission configuration.
/// </summary>
public sealed class VendorStore : AggregateRoot
{
    public const decimal DefaultCommissionRate = 0.10m;

    public Guid OwnerUserId { get; private set; }
    public Slug Slug { get; private set; }
    public string NameEn { get; private set; } = string.Empty;
    public string NameAr { get; private set; } = string.Empty;
    public string DescriptionEn { get; private set; } = string.Empty;
    public string DescriptionAr { get; private set; } = string.Empty;
    public string? SupportEmail { get; private set; }
    public string? SupportPhone { get; private set; }
    public string? OriginCity { get; private set; }
    public string? LogoUrl { get; private set; }
    public int ReturnPolicyDays { get; private set; } = 14;
    public int EstimatedShippingDays { get; private set; } = 2;
    public bool IsAcceptingOrders { get; private set; } = true;
    public VendorStatus Status { get; private set; }
    public decimal CommissionRate { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset? ApprovedAtUtc { get; private set; }

    private VendorStore() { }

    public static VendorStore Create(
        Guid ownerUserId,
        Slug slug,
        string nameEn,
        string nameAr,
        string descriptionEn,
        string descriptionAr,
        DateTimeOffset utcNow,
        decimal commissionRate = DefaultCommissionRate,
        bool autoApprove = false)
    {
        if (ownerUserId == Guid.Empty)
        {
            throw new DomainRuleViolationException("VENDOR_OWNER_REQUIRED", "Vendor owner user ID is required.");
        }

        if (string.IsNullOrWhiteSpace(nameEn) || string.IsNullOrWhiteSpace(nameAr))
        {
            throw new DomainRuleViolationException(
                "VENDOR_NAME_REQUIRED",
                "Both English and Arabic store names are required.");
        }

        ValidateCommissionRate(commissionRate);

        return new VendorStore
        {
            Id = Guid.NewGuid(),
            OwnerUserId = ownerUserId,
            Slug = slug,
            NameEn = nameEn.Trim(),
            NameAr = nameAr.Trim(),
            DescriptionEn = descriptionEn?.Trim() ?? string.Empty,
            DescriptionAr = descriptionAr?.Trim() ?? string.Empty,
            OriginCity = "Cairo",
            ReturnPolicyDays = 14,
            EstimatedShippingDays = 2,
            IsAcceptingOrders = true,
            Status = autoApprove ? VendorStatus.Approved : VendorStatus.Pending,
            CommissionRate = commissionRate,
            CreatedAtUtc = utcNow,
            ApprovedAtUtc = autoApprove ? utcNow : null
        };
    }

    public void UpdateSettings(
        string nameEn,
        string nameAr,
        string descriptionEn,
        string descriptionAr,
        string? supportEmail,
        string? supportPhone,
        string? originCity,
        string? logoUrl,
        int returnPolicyDays,
        int estimatedShippingDays,
        bool isAcceptingOrders)
    {
        if (string.IsNullOrWhiteSpace(nameEn) || string.IsNullOrWhiteSpace(nameAr))
        {
            throw new DomainRuleViolationException(
                "VENDOR_NAME_REQUIRED",
                "Both English and Arabic store names are required.");
        }

        if (returnPolicyDays is < 0 or > 90)
        {
            throw new DomainRuleViolationException("VENDOR_RETURN_POLICY_INVALID", "Return policy must be between 0 and 90 days.");
        }

        if (estimatedShippingDays is < 1 or > 30)
        {
            throw new DomainRuleViolationException("VENDOR_SHIPPING_DAYS_INVALID", "Shipping SLA must be between 1 and 30 days.");
        }

        NameEn = nameEn.Trim();
        NameAr = nameAr.Trim();
        DescriptionEn = descriptionEn?.Trim() ?? string.Empty;
        DescriptionAr = descriptionAr?.Trim() ?? string.Empty;
        SupportEmail = string.IsNullOrWhiteSpace(supportEmail) ? null : supportEmail.Trim();
        SupportPhone = string.IsNullOrWhiteSpace(supportPhone) ? null : supportPhone.Trim();
        OriginCity = string.IsNullOrWhiteSpace(originCity) ? null : originCity.Trim();
        LogoUrl = string.IsNullOrWhiteSpace(logoUrl) ? null : logoUrl.Trim();
        ReturnPolicyDays = returnPolicyDays;
        EstimatedShippingDays = estimatedShippingDays;
        IsAcceptingOrders = isAcceptingOrders;
    }

    public void Approve(DateTimeOffset utcNow)
    {
        if (Status == VendorStatus.Approved) return;
        Status = VendorStatus.Approved;
        ApprovedAtUtc ??= utcNow;
    }

    public void Suspend()
    {
        if (Status == VendorStatus.Suspended) return;
        Status = VendorStatus.Suspended;
    }

    public void UpdateCommissionRate(decimal newRate)
    {
        ValidateCommissionRate(newRate);
        CommissionRate = newRate;
    }

    public void EnsureCanSell()
    {
        if (Status != VendorStatus.Approved)
        {
            throw new DomainRuleViolationException(
                "VENDOR_NOT_APPROVED",
                $"Vendor store '{NameEn}' is currently '{Status}' and cannot accept orders.");
        }

        if (!IsAcceptingOrders)
        {
            throw new DomainRuleViolationException(
                "VENDOR_PAUSED",
                $"Vendor store '{NameEn}' is temporarily paused by the merchant.");
        }
    }

    public void EnsureOwnedBy(Guid userId)
    {
        if (OwnerUserId != userId)
        {
            throw new DomainRuleViolationException(
                "VENDOR_OWNERSHIP_DENIED",
                "User does not own this vendor store.");
        }
    }

    private static void ValidateCommissionRate(decimal rate)
    {
        if (rate < 0m || rate > 0.50m)
        {
            throw new DomainRuleViolationException(
                "COMMISSION_OUT_OF_RANGE",
                $"Commission rate must be between 0.00 and 0.50 (received {rate}).");
        }
    }
}

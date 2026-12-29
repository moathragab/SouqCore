using SouqCore.Domain.Common;
using SouqCore.Domain.ValueObjects;

namespace SouqCore.Domain.Entities;

/// <summary>
/// Bilingual catalog product owned exclusively by a single vendor store.
/// </summary>
public sealed class Product : AggregateRoot
{
    public Guid VendorStoreId { get; private set; }
    public SkuCode Sku { get; private set; }
    public string NameEn { get; private set; } = string.Empty;
    public string NameAr { get; private set; } = string.Empty;
    public string Category { get; private set; } = string.Empty;
    public string DescriptionEn { get; private set; } = string.Empty;
    public string DescriptionAr { get; private set; } = string.Empty;
    public Money Price { get; private set; }
    public string ImageUrl { get; private set; } = string.Empty;
    public bool IsActive { get; private set; } = true;
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    private Product() { }

    public static Product Create(
        Guid vendorStoreId,
        SkuCode sku,
        string nameEn,
        string nameAr,
        string category,
        string descriptionEn,
        string descriptionAr,
        Money price,
        string imageUrl,
        DateTimeOffset utcNow)
    {
        if (vendorStoreId == Guid.Empty)
        {
            throw new DomainRuleViolationException("PRODUCT_VENDOR_REQUIRED", "VendorStoreId is required.");
        }

        if (string.IsNullOrWhiteSpace(nameEn) || string.IsNullOrWhiteSpace(nameAr))
        {
            throw new DomainRuleViolationException(
                "PRODUCT_NAME_REQUIRED",
                "Both English and Arabic product names are required.");
        }

        if (string.IsNullOrWhiteSpace(category))
        {
            throw new DomainRuleViolationException("PRODUCT_CATEGORY_REQUIRED", "Product category is required.");
        }

        if (price.Amount <= 0m)
        {
            throw new DomainRuleViolationException("PRODUCT_PRICE_INVALID", "Product price must be greater than zero.");
        }

        return new Product
        {
            Id = Guid.NewGuid(),
            VendorStoreId = vendorStoreId,
            Sku = sku,
            NameEn = nameEn.Trim(),
            NameAr = nameAr.Trim(),
            Category = category.Trim(),
            DescriptionEn = descriptionEn?.Trim() ?? string.Empty,
            DescriptionAr = descriptionAr?.Trim() ?? string.Empty,
            Price = price,
            ImageUrl = imageUrl?.Trim() ?? string.Empty,
            IsActive = true,
            CreatedAtUtc = utcNow,
            UpdatedAtUtc = utcNow
        };
    }

    public void UpdateDetails(
        string nameEn,
        string nameAr,
        string category,
        string descriptionEn,
        string descriptionAr,
        Money price,
        string imageUrl,
        DateTimeOffset utcNow)
    {
        if (string.IsNullOrWhiteSpace(nameEn) || string.IsNullOrWhiteSpace(nameAr))
        {
            throw new DomainRuleViolationException(
                "PRODUCT_NAME_REQUIRED",
                "Both English and Arabic product names are required.");
        }

        if (string.IsNullOrWhiteSpace(category))
        {
            throw new DomainRuleViolationException("PRODUCT_CATEGORY_REQUIRED", "Product category is required.");
        }

        if (price.Amount <= 0m)
        {
            throw new DomainRuleViolationException("PRODUCT_PRICE_INVALID", "Product price must be greater than zero.");
        }

        NameEn = nameEn.Trim();
        NameAr = nameAr.Trim();
        Category = category.Trim();
        DescriptionEn = descriptionEn?.Trim() ?? string.Empty;
        DescriptionAr = descriptionAr?.Trim() ?? string.Empty;
        Price = price;
        ImageUrl = imageUrl?.Trim() ?? string.Empty;
        UpdatedAtUtc = utcNow;
    }

    public void EnsureOwnedBy(Guid vendorStoreId)
    {
        if (VendorStoreId != vendorStoreId)
        {
            throw new DomainRuleViolationException(
                "PRODUCT_OWNERSHIP_DENIED",
                $"Product '{Sku}' does not belong to vendor store '{vendorStoreId}'.");
        }
    }

    public void EnsurePurchasable()
    {
        if (!IsActive)
        {
            throw new DomainRuleViolationException(
                "PRODUCT_INACTIVE",
                $"Product '{Sku}' is currently inactive.");
        }
    }

    public void Activate(DateTimeOffset utcNow)
    {
        IsActive = true;
        UpdatedAtUtc = utcNow;
    }

    public void Deactivate(DateTimeOffset utcNow)
    {
        IsActive = false;
        UpdatedAtUtc = utcNow;
    }
}

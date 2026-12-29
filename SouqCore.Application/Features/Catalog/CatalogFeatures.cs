using FluentValidation;
using SouqCore.Application.Abstractions;
using SouqCore.Application.Common;
using SouqCore.Domain.Enums;

namespace SouqCore.Application.Features.Catalog;

public sealed record VendorSummaryDto(
    Guid Id,
    string Slug,
    string NameEn,
    string NameAr,
    string DescriptionEn,
    string DescriptionAr,
    VendorStatus Status,
    int ReturnPolicyDays = 14,
    int EstimatedShippingDays = 2,
    bool IsAcceptingOrders = true,
    string? SupportEmail = null,
    string? SupportPhone = null,
    string? OriginCity = null,
    string? LogoUrl = null);

public sealed record ProductSummaryDto(
    Guid Id,
    Guid VendorStoreId,
    string VendorNameEn,
    string VendorNameAr,
    string Sku,
    string NameEn,
    string NameAr,
    string Category,
    decimal Price,
    string Currency,
    string ImageUrl,
    int AvailableQuantity,
    int ReservedQuantity,
    bool IsLowStock,
    double AverageRating = 0,
    int ReviewCount = 0);

public sealed record ProductDetailDto(
    Guid Id,
    Guid VendorStoreId,
    string VendorSlug,
    string VendorNameEn,
    string VendorNameAr,
    string Sku,
    string NameEn,
    string NameAr,
    string Category,
    string DescriptionEn,
    string DescriptionAr,
    decimal Price,
    string Currency,
    string ImageUrl,
    int AvailableQuantity,
    int ReservedQuantity,
    int LowStockThreshold,
    bool IsLowStock,
    double AverageRating = 0,
    int ReviewCount = 0,
    bool IsActive = true,
    int ReturnPolicyDays = 14,
    int EstimatedShippingDays = 2,
    bool VendorAcceptingOrders = true,
    string? VendorOriginCity = null);

public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int TotalCount,
    int Page,
    int PageSize);

public sealed record SearchProductsQuery(
    string? SearchText = null,
    string? Category = null,
    Guid? VendorStoreId = null,
    decimal? MinPrice = null,
    decimal? MaxPrice = null,
    bool InStockOnly = false,
    string SortBy = "featured",
    int Page = 1,
    int PageSize = 20) : IQuery<PagedResult<ProductSummaryDto>>;

public sealed class SearchProductsValidator : AbstractValidator<SearchProductsQuery>
{
    public SearchProductsValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 50);
        RuleFor(x => x.MinPrice).GreaterThanOrEqualTo(0m).When(x => x.MinPrice.HasValue);
        RuleFor(x => x.MaxPrice).GreaterThanOrEqualTo(0m).When(x => x.MaxPrice.HasValue);
    }
}

internal sealed class SearchProductsHandler(
    IProductRepository products,
    IVendorStoreRepository stores,
    IInventoryRepository inventories,
    IProductReviewRepository? reviews = null) : IQueryHandler<SearchProductsQuery, PagedResult<ProductSummaryDto>>
{
    public async Task<PagedResult<ProductSummaryDto>> HandleAsync(SearchProductsQuery query, CancellationToken ct)
    {
        var approvedStores = (await stores.ListAllAsync(VendorStatus.Approved, ct))
            .ToDictionary(s => s.Id);
        var activeProducts = await products.ListActiveAsync(ct);

        var filteredProducts = activeProducts
            .Where(p => approvedStores.ContainsKey(p.VendorStoreId))
            .Where(p => !query.VendorStoreId.HasValue || p.VendorStoreId == query.VendorStoreId.Value)
            .Where(p => string.IsNullOrWhiteSpace(query.Category) ||
                        string.Equals(p.Category, query.Category.Trim(), StringComparison.OrdinalIgnoreCase))
            .Where(p => !query.MinPrice.HasValue || p.Price.Amount >= query.MinPrice.Value)
            .Where(p => !query.MaxPrice.HasValue || p.Price.Amount <= query.MaxPrice.Value)
            .Where(p => string.IsNullOrWhiteSpace(query.SearchText) ||
                        p.NameEn.Contains(query.SearchText.Trim(), StringComparison.OrdinalIgnoreCase) ||
                        p.NameAr.Contains(query.SearchText.Trim(), StringComparison.OrdinalIgnoreCase) ||
                        p.Sku.Value.Contains(query.SearchText.Trim(), StringComparison.OrdinalIgnoreCase))
            .ToList();

        var productIds = filteredProducts.Select(p => p.Id).ToList();
        var invMap = (await inventories.GetByProductIdsAsync(productIds, ct))
            .ToDictionary(i => i.ProductId);
        var reviewStats = reviews is null
            ? []
            : (await reviews.ListByProductsAsync(productIds, ct))
                .GroupBy(r => r.ProductId)
                .ToDictionary(g => g.Key, g => (Avg: Math.Round(g.Average(x => x.Rating), 1), Count: g.Count()));

        var projected = filteredProducts
            .Select(p =>
            {
                var store = approvedStores[p.VendorStoreId];
                invMap.TryGetValue(p.Id, out var inv);
                reviewStats.TryGetValue(p.Id, out var stats);
                var avail = inv?.AvailableQuantity ?? 0;
                var reserved = inv?.ReservedQuantity ?? 0;
                var low = inv?.IsLowStock ?? true;

                return (Product: p, Summary: new ProductSummaryDto(
                    p.Id,
                    store.Id,
                    store.NameEn,
                    store.NameAr,
                    p.Sku.Value,
                    p.NameEn,
                    p.NameAr,
                    p.Category,
                    p.Price.Amount,
                    p.Price.Currency,
                    p.ImageUrl,
                    avail,
                    reserved,
                    low,
                    stats.Avg,
                    stats.Count));
            })
            .Where(x => !query.InStockOnly || x.Summary.AvailableQuantity > 0);

        projected = query.SortBy.Trim().ToLowerInvariant() switch
        {
            "price_asc" => projected.OrderBy(x => x.Summary.Price),
            "price_desc" => projected.OrderByDescending(x => x.Summary.Price),
            "newest" => projected.OrderByDescending(x => x.Product.CreatedAtUtc),
            _ => projected.OrderByDescending(x => x.Summary.AvailableQuantity > 0).ThenBy(x => x.Product.CreatedAtUtc)
        };

        var materialized = projected.Select(x => x.Summary).ToList();
        var total = materialized.Count;
        var pageItems = materialized
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToList();

        return new PagedResult<ProductSummaryDto>(pageItems, total, query.Page, query.PageSize);
    }
}

public sealed record GetProductByIdQuery(Guid ProductId) : IQuery<ProductDetailDto>;

internal sealed class GetProductByIdHandler(
    IProductRepository products,
    IVendorStoreRepository stores,
    IInventoryRepository inventories,
    IProductReviewRepository? reviews = null) : IQueryHandler<GetProductByIdQuery, ProductDetailDto>
{
    public async Task<ProductDetailDto> HandleAsync(GetProductByIdQuery query, CancellationToken ct)
    {
        var product = await products.GetByIdAsync(query.ProductId, ct)
            ?? throw new NotFoundAppException("PRODUCT_NOT_FOUND", "Product was not found.");

        if (!product.IsActive)
        {
            throw new NotFoundAppException("PRODUCT_NOT_FOUND", "Product is not active.");
        }

        var store = await stores.GetByIdAsync(product.VendorStoreId, ct);
        if (store is null || store.Status != VendorStatus.Approved)
        {
            throw new NotFoundAppException("PRODUCT_NOT_FOUND", "Vendor store is unavailable.");
        }

        var inv = await inventories.GetByProductIdAsync(product.Id, ct);
        var prodReviews = reviews is null ? [] : await reviews.ListByProductAsync(product.Id, ct);
        var avgRating = prodReviews.Count == 0 ? 0d : Math.Round(prodReviews.Average(r => r.Rating), 1);

        return new ProductDetailDto(
            product.Id,
            store.Id,
            store.Slug.Value,
            store.NameEn,
            store.NameAr,
            product.Sku.Value,
            product.NameEn,
            product.NameAr,
            product.Category,
            product.DescriptionEn,
            product.DescriptionAr,
            product.Price.Amount,
            product.Price.Currency,
            product.ImageUrl,
            inv?.AvailableQuantity ?? 0,
            inv?.ReservedQuantity ?? 0,
            inv?.LowStockThreshold ?? 0,
            inv?.IsLowStock ?? true,
            avgRating,
            prodReviews.Count,
            product.IsActive,
            store.ReturnPolicyDays,
            store.EstimatedShippingDays,
            store.IsAcceptingOrders,
            store.OriginCity);
    }
}

public sealed record GetApprovedVendorsQuery : IQuery<IReadOnlyList<VendorSummaryDto>>;

internal sealed class GetApprovedVendorsHandler(IVendorStoreRepository stores)
    : IQueryHandler<GetApprovedVendorsQuery, IReadOnlyList<VendorSummaryDto>>
{
    public async Task<IReadOnlyList<VendorSummaryDto>> HandleAsync(GetApprovedVendorsQuery query, CancellationToken ct)
    {
        var approved = await stores.ListAllAsync(VendorStatus.Approved, ct);
        return approved
            .Select(s => new VendorSummaryDto(
                s.Id,
                s.Slug.Value,
                s.NameEn,
                s.NameAr,
                s.DescriptionEn,
                s.DescriptionAr,
                s.Status,
                s.ReturnPolicyDays,
                s.EstimatedShippingDays,
                s.IsAcceptingOrders,
                s.SupportEmail,
                s.SupportPhone,
                s.OriginCity,
                s.LogoUrl))
            .ToList();
    }
}

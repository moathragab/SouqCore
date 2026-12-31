using System.Text.Json;
using FluentValidation;
using SouqCore.Application.Abstractions;
using SouqCore.Application.Common;
using SouqCore.Application.Features.Catalog;
using SouqCore.Application.Features.Orders;
using SouqCore.Domain.Entities;
using SouqCore.Domain.Enums;
using SouqCore.Domain.ValueObjects;

namespace SouqCore.Application.Features.VendorStudio;

public sealed record LedgerEntryDto(
    Guid Id,
    Guid VendorOrderId,
    LedgerEntryType EntryType,
    decimal SignedAmount,
    string Currency,
    string ReferenceId,
    DateTimeOffset CreatedAtUtc);

public sealed record VendorDashboardDto(
    VendorSummaryDto Store,
    decimal NetBalance,
    decimal GrossSales,
    decimal TotalPlatformFees,
    decimal TotalRefunds,
    IReadOnlyList<ProductDetailDto> Products,
    IReadOnlyList<ProductSummaryDto> LowStockProducts,
    IReadOnlyList<VendorOrderDto> SubOrders,
    IReadOnlyList<LedgerEntryDto> LedgerEntries,
    decimal CommissionRate = 0.10m,
    int PendingOrdersCount = 0);

public sealed record CreateProductCommand(
    string Sku,
    string NameEn,
    string NameAr,
    string Category,
    string DescriptionEn,
    string DescriptionAr,
    decimal Price,
    string Currency,
    string ImageUrl,
    int InitialStock,
    int LowStockThreshold) : ICommand<ProductDetailDto>;

public sealed class CreateProductValidator : AbstractValidator<CreateProductCommand>
{
    public CreateProductValidator()
    {
        RuleFor(x => x.Sku).NotEmpty().MinimumLength(3).MaximumLength(32);
        RuleFor(x => x.NameEn).NotEmpty().MaximumLength(150);
        RuleFor(x => x.NameAr).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Category).NotEmpty().MaximumLength(80);
        RuleFor(x => x.DescriptionEn).MaximumLength(1000);
        RuleFor(x => x.DescriptionAr).MaximumLength(1000);
        RuleFor(x => x.ImageUrl).MaximumLength(500);
        RuleFor(x => x.Price).GreaterThan(0m);
        RuleFor(x => x.InitialStock).GreaterThanOrEqualTo(0);
        RuleFor(x => x.LowStockThreshold).GreaterThanOrEqualTo(0);
    }
}

internal sealed class CreateProductHandler(
    ICurrentUserService currentUser,
    IVendorStoreRepository stores,
    IProductRepository products,
    IInventoryRepository inventories,
    IUnitOfWork unitOfWork,
    IClock clock,
    IPlatformSettingRepository? settings = null,
    IRealtimeNotifier? realtimeNotifier = null) : ICommandHandler<CreateProductCommand, ProductDetailDto>
{
    public async Task<ProductDetailDto> HandleAsync(CreateProductCommand command, CancellationToken ct)
    {
        if (settings is not null)
        {
            var cfg = await settings.GetAsync(ct);
            if (cfg is { MaintenanceModeEnabled: true })
            {
                throw new ForbiddenAppException("MAINTENANCE_MODE", "Catalog modifications are paused during scheduled maintenance.");
            }
        }

        var vendorStoreId = currentUser.RequireVendorStoreId();
        var store = await stores.GetByIdAsync(vendorStoreId, ct)
            ?? throw new NotFoundAppException("VENDOR_NOT_FOUND", "Vendor store was not found.");
        store.EnsureCanSell();

        var sku = SkuCode.Of(command.Sku);
        if (await products.ExistsBySkuAsync(sku.Value, ct))
        {
            throw new ConflictAppException("SKU_EXISTS", $"Product SKU '{sku.Value}' already exists.");
        }

        var now = clock.UtcNow;
        var product = Product.Create(
            store.Id,
            sku,
            command.NameEn,
            command.NameAr,
            command.Category,
            command.DescriptionEn,
            command.DescriptionAr,
            Money.Of(command.Price, command.Currency),
            command.ImageUrl,
            now);

        var inv = InventoryItem.Create(product.Id, command.InitialStock, command.LowStockThreshold, now);

        await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            await products.AddAsync(product, token);
            await inventories.AddItemAsync(inv, token);
            await unitOfWork.SaveChangesAsync(token);
            return true;
        }, ct);

        if (realtimeNotifier is not null)
        {
            await realtimeNotifier.NotifyCatalogUpdatedAsync("product-created", product.Id, ct);
        }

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
            inv.AvailableQuantity,
            inv.ReservedQuantity,
            inv.LowStockThreshold,
            inv.IsLowStock,
            IsActive: product.IsActive,
            ReturnPolicyDays: store.ReturnPolicyDays,
            EstimatedShippingDays: store.EstimatedShippingDays,
            VendorAcceptingOrders: store.IsAcceptingOrders,
            VendorOriginCity: store.OriginCity);
    }
}

public sealed record UpdateProductStockCommand(
    Guid ProductId,
    decimal? NewPrice,
    int? NewAvailableStock) : ICommand<ProductDetailDto>;

public sealed class UpdateProductStockValidator : AbstractValidator<UpdateProductStockCommand>
{
    public UpdateProductStockValidator()
    {
        RuleFor(x => x.ProductId).NotEmpty();
        RuleFor(x => x.NewPrice).GreaterThan(0m).When(x => x.NewPrice.HasValue);
        RuleFor(x => x.NewAvailableStock).GreaterThanOrEqualTo(0).When(x => x.NewAvailableStock.HasValue);
    }
}

internal sealed class UpdateProductStockHandler(
    ICurrentUserService currentUser,
    IVendorStoreRepository stores,
    IProductRepository products,
    IInventoryRepository inventories,
    IRealtimeNotifier realtimeNotifier,
    IUnitOfWork unitOfWork,
    IClock clock) : ICommandHandler<UpdateProductStockCommand, ProductDetailDto>
{
    public async Task<ProductDetailDto> HandleAsync(UpdateProductStockCommand command, CancellationToken ct)
    {
        var vendorStoreId = currentUser.RequireVendorStoreId();
        var store = await stores.GetByIdAsync(vendorStoreId, ct)
            ?? throw new NotFoundAppException("VENDOR_NOT_FOUND", "Vendor store not found.");

        if (store.Status != VendorStatus.Approved)
        {
            throw new Domain.Common.DomainRuleViolationException(
                "VENDOR_NOT_APPROVED",
                $"Vendor store '{store.NameEn}' is currently '{store.Status}' and cannot modify products.");
        }

        var product = await products.GetByIdAsync(command.ProductId, ct)
            ?? throw new NotFoundAppException("PRODUCT_NOT_FOUND", "Product not found.");

        // Strict tenant isolation: Vendor cannot mutate another vendor's product
        product.EnsureOwnedBy(vendorStoreId);

        var inv = await inventories.GetByProductIdAsync(product.Id, ct)
            ?? throw new NotFoundAppException("INVENTORY_NOT_FOUND", "Inventory item not found.");

        var now = clock.UtcNow;
        if (command.NewPrice.HasValue)
        {
            product.UpdateDetails(
                product.NameEn,
                product.NameAr,
                product.Category,
                product.DescriptionEn,
                product.DescriptionAr,
                Money.Of(command.NewPrice.Value, product.Price.Currency),
                product.ImageUrl,
                now);
        }

        if (command.NewAvailableStock.HasValue)
        {
            inv.SetAvailableQuantity(command.NewAvailableStock.Value, now);
        }

        await unitOfWork.SaveChangesAsync(ct);

        if (inv.IsLowStock)
        {
            await realtimeNotifier.NotifyLowStockAsync(store.Id, product.Id, product.Sku.Value, inv.AvailableQuantity, ct);
        }

        await realtimeNotifier.NotifyCatalogUpdatedAsync("product-stock", product.Id, ct);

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
            inv.AvailableQuantity,
            inv.ReservedQuantity,
            inv.LowStockThreshold,
            inv.IsLowStock,
            IsActive: product.IsActive,
            ReturnPolicyDays: store.ReturnPolicyDays,
            EstimatedShippingDays: store.EstimatedShippingDays,
            VendorAcceptingOrders: store.IsAcceptingOrders,
            VendorOriginCity: store.OriginCity);
    }
}

public sealed record GetVendorDashboardQuery : IQuery<VendorDashboardDto>;

internal sealed class GetVendorDashboardHandler(
    ICurrentUserService currentUser,
    IVendorStoreRepository stores,
    IProductRepository products,
    IInventoryRepository inventories,
    IOrderRepository orders,
    ILedgerRepository ledger) : IQueryHandler<GetVendorDashboardQuery, VendorDashboardDto>
{
    public async Task<VendorDashboardDto> HandleAsync(GetVendorDashboardQuery query, CancellationToken ct)
    {
        var vendorStoreId = currentUser.RequireVendorStoreId();
        var store = await stores.GetByIdAsync(vendorStoreId, ct)
            ?? throw new NotFoundAppException("VENDOR_NOT_FOUND", "Vendor store not found.");

        var vendorProducts = await products.ListByVendorAsync(vendorStoreId, ct);
        var invMap = (await inventories.GetByProductIdsAsync(vendorProducts.Select(p => p.Id).ToList(), ct))
            .ToDictionary(i => i.ProductId);

        var detailDtos = vendorProducts.Select(p =>
        {
            invMap.TryGetValue(p.Id, out var inv);
            return new ProductDetailDto(
                p.Id,
                store.Id,
                store.Slug.Value,
                store.NameEn,
                store.NameAr,
                p.Sku.Value,
                p.NameEn,
                p.NameAr,
                p.Category,
                p.DescriptionEn,
                p.DescriptionAr,
                p.Price.Amount,
                p.Price.Currency,
                p.ImageUrl,
                inv?.AvailableQuantity ?? 0,
                inv?.ReservedQuantity ?? 0,
                inv?.LowStockThreshold ?? 0,
                inv?.IsLowStock ?? true,
                IsActive: p.IsActive,
                ReturnPolicyDays: store.ReturnPolicyDays,
                EstimatedShippingDays: store.EstimatedShippingDays,
                VendorAcceptingOrders: store.IsAcceptingOrders,
                VendorOriginCity: store.OriginCity);
        }).ToList();

        var lowStock = detailDtos
            .Where(d => d.IsLowStock)
            .Select(d => new ProductSummaryDto(
                d.Id, d.VendorStoreId, d.VendorNameEn, d.VendorNameAr,
                d.Sku, d.NameEn, d.NameAr, d.Category, d.Price, d.Currency,
                d.ImageUrl, d.AvailableQuantity, d.ReservedQuantity, d.IsLowStock))
            .ToList();

        var subOrders = (await orders.ListSubOrdersByVendorAsync(vendorStoreId, ct))
            .Select(v => OrderMapper.MapSubOrder(v, store))
            .ToList();

        var entries = await ledger.ListByVendorAsync(vendorStoreId, ct);
        var saleCredits = entries.Where(e => e.EntryType == LedgerEntryType.SaleCredit).Sum(e => e.SignedAmount);
        var grossFees = entries.Where(e => e.EntryType == LedgerEntryType.PlatformFee).Sum(e => e.SignedAmount);
        var feeReversals = entries.Where(e => e.EntryType == LedgerEntryType.PlatformFeeReversal).Sum(e => e.SignedAmount);
        var refunds = entries.Where(e => e.EntryType == LedgerEntryType.RefundReversal).Sum(e => e.SignedAmount);
        var netFees = grossFees + feeReversals;
        var netBalance = saleCredits + refunds;

        var ledgerDtos = entries
            .Select(e => new LedgerEntryDto(e.Id, e.VendorOrderId, e.EntryType, e.SignedAmount, e.Currency, e.ReferenceId, e.CreatedAtUtc))
            .ToList();

        var pendingFulfillment = subOrders.Count(s => s.Status is VendorOrderStatus.Paid or VendorOrderStatus.Processing);

        return new VendorDashboardDto(
            new VendorSummaryDto(
                store.Id,
                store.Slug.Value,
                store.NameEn,
                store.NameAr,
                store.DescriptionEn,
                store.DescriptionAr,
                store.Status,
                store.ReturnPolicyDays,
                store.EstimatedShippingDays,
                store.IsAcceptingOrders,
                store.SupportEmail,
                store.SupportPhone,
                store.OriginCity,
                store.LogoUrl),
            netBalance,
            saleCredits + grossFees,
            netFees,
            Math.Abs(refunds),
            detailDtos,
            lowStock,
            subOrders,
            ledgerDtos,
            store.CommissionRate,
            pendingFulfillment);
    }
}

public sealed record AdvanceVendorOrderStatusCommand(
    Guid VendorOrderId,
    VendorOrderStatus TargetStatus,
    string? TrackingCode = null) : ICommand<VendorOrderDto>;

public sealed class AdvanceVendorOrderStatusValidator : AbstractValidator<AdvanceVendorOrderStatusCommand>
{
    public AdvanceVendorOrderStatusValidator()
    {
        RuleFor(x => x.VendorOrderId).NotEmpty();
        RuleFor(x => x.TrackingCode).MaximumLength(80).When(x => !string.IsNullOrWhiteSpace(x.TrackingCode));
    }
}

internal sealed class AdvanceVendorOrderStatusHandler(
    ICurrentUserService currentUser,
    IOrderRepository orders,
    IVendorStoreRepository stores,
    IReliabilityRepository reliability,
    IRealtimeNotifier realtimeNotifier,
    IUnitOfWork unitOfWork,
    IClock clock,
    INotificationRepository? notifications = null) : ICommandHandler<AdvanceVendorOrderStatusCommand, VendorOrderDto>
{
    public async Task<VendorOrderDto> HandleAsync(AdvanceVendorOrderStatusCommand command, CancellationToken ct)
    {
        var vendorStoreId = currentUser.RequireVendorStoreId();
        var order = await orders.GetByVendorOrderIdAsync(command.VendorOrderId, ct)
            ?? throw new NotFoundAppException("VENDOR_ORDER_NOT_FOUND", "Vendor sub-order not found.");

        var now = clock.UtcNow;
        var previousMasterStatus = order.Status;
        var subOrder = order.AdvanceVendorOrderStatus(
            command.VendorOrderId,
            vendorStoreId,
            command.TargetStatus,
            command.TrackingCode,
            now);

        await reliability.AddOutboxMessageAsync(
            OutboxMessage.Create(
                "VendorOrderStatusChanged",
                JsonSerializer.Serialize(new { MasterOrderId = order.Id, VendorOrderId = subOrder.Id, subOrder.SubOrderNumber, Status = subOrder.Status.ToString() }),
                now),
            ct);

        UserNotification? customerNote = null;
        if (notifications is not null)
        {
            var statusAr = subOrder.Status switch
            {
                VendorOrderStatus.Paid => "تم الدفع",
                VendorOrderStatus.Processing => "قيد التجهيز",
                VendorOrderStatus.Shipped => "تم الشحن",
                VendorOrderStatus.Delivered => "تم التسليم",
                VendorOrderStatus.Cancelled => "ملغي",
                VendorOrderStatus.Refunded => "مسترد",
                _ => "محجوز"
            };
            var trackingSuffixEn = string.IsNullOrWhiteSpace(subOrder.TrackingCode) ? string.Empty : $" · Tracking: {subOrder.TrackingCode}";
            var trackingSuffixAr = string.IsNullOrWhiteSpace(subOrder.TrackingCode) ? string.Empty : $" · التتبع: {subOrder.TrackingCode}";
            customerNote = UserNotification.Create(
                order.CustomerId,
                $"Shipment Update · {subOrder.SubOrderNumber}",
                $"تحديث الشحنة · {subOrder.SubOrderNumber}",
                $"Your shipment is now {subOrder.Status}{trackingSuffixEn}.",
                $"أصبحت حالة شحنتك الآن: {statusAr}{trackingSuffixAr}.",
                NotificationCategory.Order,
                "/orders",
                now);
            await notifications.AddAsync(customerNote, ct);
        }

        await unitOfWork.SaveChangesAsync(ct);

        await realtimeNotifier.NotifyVendorOrderUpdatedAsync(
            order.CustomerId,
            subOrder.VendorStoreId,
            subOrder.Id,
            subOrder.SubOrderNumber,
            subOrder.Status,
            ct);

        if (order.Status != previousMasterStatus)
        {
            await realtimeNotifier.NotifyMasterOrderUpdatedAsync(
                order.CustomerId,
                order.Id,
                order.OrderNumber,
                order.Status,
                ct);
        }

        if (customerNote is not null)
        {
            await realtimeNotifier.NotifyUserNotificationAsync(order.CustomerId, customerNote.Id, customerNote.TitleEn, customerNote.TitleAr, ct);
        }

        var store = await stores.GetByIdAsync(vendorStoreId, ct);
        return OrderMapper.MapSubOrder(subOrder, store);
    }
}

public sealed record UpdateProductDetailsCommand(
    Guid ProductId,
    string NameEn,
    string NameAr,
    string Category,
    string DescriptionEn,
    string DescriptionAr,
    decimal Price,
    string ImageUrl,
    bool IsActive) : ICommand<ProductDetailDto>;

public sealed class UpdateProductDetailsValidator : AbstractValidator<UpdateProductDetailsCommand>
{
    public UpdateProductDetailsValidator()
    {
        RuleFor(x => x.ProductId).NotEmpty();
        RuleFor(x => x.NameEn).NotEmpty().MaximumLength(150);
        RuleFor(x => x.NameAr).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Category).NotEmpty().MaximumLength(80);
        RuleFor(x => x.DescriptionEn).MaximumLength(1000);
        RuleFor(x => x.DescriptionAr).MaximumLength(1000);
        RuleFor(x => x.ImageUrl).MaximumLength(500);
        RuleFor(x => x.Price).GreaterThan(0m);
    }
}

internal sealed class UpdateProductDetailsHandler(
    ICurrentUserService currentUser,
    IVendorStoreRepository stores,
    IProductRepository products,
    IInventoryRepository inventories,
    IUnitOfWork unitOfWork,
    IClock clock,
    IRealtimeNotifier? realtimeNotifier = null) : ICommandHandler<UpdateProductDetailsCommand, ProductDetailDto>
{
    public async Task<ProductDetailDto> HandleAsync(UpdateProductDetailsCommand command, CancellationToken ct)
    {
        var vendorStoreId = currentUser.RequireVendorStoreId();
        var store = await stores.GetByIdAsync(vendorStoreId, ct)
            ?? throw new NotFoundAppException("VENDOR_NOT_FOUND", "Vendor store not found.");

        if (store.Status != VendorStatus.Approved)
        {
            throw new Domain.Common.DomainRuleViolationException(
                "VENDOR_NOT_APPROVED",
                $"Vendor store '{store.NameEn}' is currently '{store.Status}' and cannot modify products.");
        }

        var product = await products.GetByIdAsync(command.ProductId, ct)
            ?? throw new NotFoundAppException("PRODUCT_NOT_FOUND", "Product not found.");
        product.EnsureOwnedBy(vendorStoreId);

        var now = clock.UtcNow;
        product.UpdateDetails(
            command.NameEn,
            command.NameAr,
            command.Category,
            command.DescriptionEn,
            command.DescriptionAr,
            Money.Of(command.Price, product.Price.Currency),
            command.ImageUrl,
            now);

        if (command.IsActive) product.Activate(now);
        else product.Deactivate(now);

        await unitOfWork.SaveChangesAsync(ct);

        if (realtimeNotifier is not null)
        {
            await realtimeNotifier.NotifyCatalogUpdatedAsync("product-details", product.Id, ct);
        }

        var inv = await inventories.GetByProductIdAsync(product.Id, ct);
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
            IsActive: product.IsActive,
            ReturnPolicyDays: store.ReturnPolicyDays,
            EstimatedShippingDays: store.EstimatedShippingDays,
            VendorAcceptingOrders: store.IsAcceptingOrders,
            VendorOriginCity: store.OriginCity);
    }
}

public sealed record UpdateVendorSettingsCommand(
    string NameEn,
    string NameAr,
    string DescriptionEn,
    string DescriptionAr,
    string? SupportEmail,
    string? SupportPhone,
    string? OriginCity,
    string? LogoUrl,
    int ReturnPolicyDays,
    int EstimatedShippingDays,
    bool IsAcceptingOrders) : ICommand<VendorSummaryDto>;

public sealed class UpdateVendorSettingsValidator : AbstractValidator<UpdateVendorSettingsCommand>
{
    public UpdateVendorSettingsValidator()
    {
        RuleFor(x => x.NameEn).NotEmpty().MaximumLength(120);
        RuleFor(x => x.NameAr).NotEmpty().MaximumLength(120);
        RuleFor(x => x.DescriptionEn).MaximumLength(500);
        RuleFor(x => x.DescriptionAr).MaximumLength(500);
        RuleFor(x => x.SupportEmail).EmailAddress().MaximumLength(160).When(x => !string.IsNullOrWhiteSpace(x.SupportEmail));
        RuleFor(x => x.SupportPhone).MaximumLength(40).When(x => !string.IsNullOrWhiteSpace(x.SupportPhone));
        RuleFor(x => x.OriginCity).MaximumLength(80).When(x => !string.IsNullOrWhiteSpace(x.OriginCity));
        RuleFor(x => x.LogoUrl).MaximumLength(500).When(x => !string.IsNullOrWhiteSpace(x.LogoUrl));
        RuleFor(x => x.ReturnPolicyDays).InclusiveBetween(0, 90);
        RuleFor(x => x.EstimatedShippingDays).InclusiveBetween(1, 30);
    }
}

internal sealed class UpdateVendorSettingsHandler(
    ICurrentUserService currentUser,
    IVendorStoreRepository stores,
    IUnitOfWork unitOfWork,
    IRealtimeNotifier? realtimeNotifier = null) : ICommandHandler<UpdateVendorSettingsCommand, VendorSummaryDto>
{
    public async Task<VendorSummaryDto> HandleAsync(UpdateVendorSettingsCommand command, CancellationToken ct)
    {
        var vendorStoreId = currentUser.RequireVendorStoreId();
        var store = await stores.GetByIdAsync(vendorStoreId, ct)
            ?? throw new NotFoundAppException("VENDOR_NOT_FOUND", "Vendor store not found.");

        store.UpdateSettings(
            command.NameEn,
            command.NameAr,
            command.DescriptionEn,
            command.DescriptionAr,
            command.SupportEmail,
            command.SupportPhone,
            command.OriginCity,
            command.LogoUrl,
            command.ReturnPolicyDays,
            command.EstimatedShippingDays,
            command.IsAcceptingOrders);

        await unitOfWork.SaveChangesAsync(ct);

        if (realtimeNotifier is not null)
        {
            await realtimeNotifier.NotifyCatalogUpdatedAsync("vendor-settings", store.Id, ct);
        }

        return new VendorSummaryDto(
            store.Id,
            store.Slug.Value,
            store.NameEn,
            store.NameAr,
            store.DescriptionEn,
            store.DescriptionAr,
            store.Status,
            store.ReturnPolicyDays,
            store.EstimatedShippingDays,
            store.IsAcceptingOrders,
            store.SupportEmail,
            store.SupportPhone,
            store.OriginCity,
            store.LogoUrl);
    }
}

using FluentValidation;
using SouqCore.Application.Abstractions;
using SouqCore.Application.Common;
using SouqCore.Application.Features.Orders;
using SouqCore.Domain.Common;
using SouqCore.Domain.Entities;
using SouqCore.Domain.Enums;

namespace SouqCore.Application.Features.Admin;

public sealed record WebhookLogDto(Guid Id, string Provider, string EventId, string EventType, DateTimeOffset ProcessedAtUtc);
public sealed record OutboxStatusDto(Guid Id, string EventType, DateTimeOffset OccurredAtUtc, DateTimeOffset? ProcessedAtUtc, int RetryCount);

public sealed record AdminVendorDto(
    Guid Id,
    string Slug,
    string NameEn,
    string NameAr,
    VendorStatus Status,
    decimal CommissionRate,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ApprovedAtUtc,
    string? OriginCity = null,
    bool IsAcceptingOrders = true);

public sealed record AdminDashboardDto(
    decimal GrossMerchandiseVolume,
    decimal TotalRefundedVolume,
    decimal NetMerchandiseVolume,
    decimal NetPlatformCommission,
    int TotalVendors,
    int PendingVendorsCount,
    int PendingOutboxCount,
    IReadOnlyList<AdminVendorDto> Vendors,
    IReadOnlyList<WebhookLogDto> RecentWebhooks,
    IReadOnlyList<OutboxStatusDto> RecentOutboxMessages);

public sealed record GetAdminDashboardQuery : IQuery<AdminDashboardDto>;

internal sealed class GetAdminDashboardHandler(
    ICurrentUserService currentUser,
    IVendorStoreRepository stores,
    ILedgerRepository ledger,
    IReliabilityRepository reliability) : IQueryHandler<GetAdminDashboardQuery, AdminDashboardDto>
{
    public async Task<AdminDashboardDto> HandleAsync(GetAdminDashboardQuery query, CancellationToken ct)
    {
        currentUser.RequireRole(UserRole.Admin);

        var allStores = await stores.ListAllAsync(null, ct);
        var entries = await ledger.ListAllAsync(ct);
        var webhooks = await reliability.ListRecentWebhooksAsync(20, ct);
        var outbox = await reliability.ListRecentOutboxAsync(20, ct);

        var gmv = entries
            .Where(e => e.EntryType is LedgerEntryType.SaleCredit or LedgerEntryType.PlatformFee)
            .Sum(e => e.SignedAmount);

        var refundedVolume = Math.Abs(entries
            .Where(e => e.EntryType is LedgerEntryType.RefundReversal or LedgerEntryType.PlatformFeeReversal)
            .Sum(e => e.SignedAmount));

        var netCommission = entries
            .Where(e => e.EntryType is LedgerEntryType.PlatformFee or LedgerEntryType.PlatformFeeReversal)
            .Sum(e => e.SignedAmount);

        return new AdminDashboardDto(
            gmv,
            refundedVolume,
            gmv - refundedVolume,
            netCommission,
            allStores.Count,
            allStores.Count(s => s.Status == VendorStatus.Pending),
            outbox.Count(m => m.ProcessedAtUtc is null),
            allStores.Select(s => new AdminVendorDto(
                s.Id, s.Slug.Value, s.NameEn, s.NameAr, s.Status, s.CommissionRate, s.CreatedAtUtc, s.ApprovedAtUtc, s.OriginCity, s.IsAcceptingOrders)).ToList(),
            webhooks.Select(w => new WebhookLogDto(w.Id, w.Provider, w.EventId, w.EventType, w.ProcessedAtUtc)).ToList(),
            outbox.Select(o => new OutboxStatusDto(o.Id, o.EventType, o.OccurredAtUtc, o.ProcessedAtUtc, o.RetryCount)).ToList());
    }
}

public sealed record ReviewVendorStatusCommand(
    Guid VendorStoreId,
    bool Approve,
    decimal? CommissionRate = null,
    string? Note = null) : ICommand<AdminVendorDto>;

public sealed class ReviewVendorStatusValidator : AbstractValidator<ReviewVendorStatusCommand>
{
    public ReviewVendorStatusValidator()
    {
        RuleFor(x => x.VendorStoreId).NotEmpty();
        RuleFor(x => x.CommissionRate)
            .InclusiveBetween(0m, 0.50m)
            .When(x => x.CommissionRate.HasValue);
        RuleFor(x => x.Note).MaximumLength(400).When(x => !string.IsNullOrWhiteSpace(x.Note));
    }
}

internal sealed class ReviewVendorStatusHandler(
    ICurrentUserService currentUser,
    IVendorStoreRepository stores,
    IUnitOfWork unitOfWork,
    IClock clock,
    INotificationRepository? notifications = null,
    IRealtimeNotifier? realtimeNotifier = null) : ICommandHandler<ReviewVendorStatusCommand, AdminVendorDto>
{
    public async Task<AdminVendorDto> HandleAsync(ReviewVendorStatusCommand command, CancellationToken ct)
    {
        currentUser.RequireRole(UserRole.Admin);

        var store = await stores.GetByIdAsync(command.VendorStoreId, ct)
            ?? throw new NotFoundAppException("VENDOR_NOT_FOUND", "Vendor store not found.");

        var now = clock.UtcNow;
        if (command.Approve)
        {
            store.Approve(now);
        }
        else
        {
            store.Suspend();
        }

        if (command.CommissionRate.HasValue)
        {
            store.UpdateCommissionRate(command.CommissionRate.Value);
        }

        UserNotification? note = null;
        if (notifications is not null)
        {
            note = UserNotification.Create(
                store.OwnerUserId,
                command.Approve ? $"Store Approved · {store.NameEn}" : $"Store Suspended · {store.NameEn}",
                command.Approve ? $"تم اعتماد المتجر · {store.NameAr}" : $"تم تعليق المتجر · {store.NameAr}",
                string.IsNullOrWhiteSpace(command.Note)
                    ? (command.Approve ? "Your studio is now live on the marketplace." : "Your studio has been suspended by marketplace governance.")
                    : command.Note,
                string.IsNullOrWhiteSpace(command.Note)
                    ? (command.Approve ? "أصبح متجرك الآن معتمداً ومتاحاً للبيع على المنصة." : "تم تعليق نشاط متجرك مؤقتاً من قِبل الإدارة.")
                    : command.Note,
                NotificationCategory.Governance,
                "/vendor",
                now);
            await notifications.AddAsync(note, ct);
        }

        await unitOfWork.SaveChangesAsync(ct);

        if (realtimeNotifier is not null)
        {
            if (note is not null)
            {
                await realtimeNotifier.NotifyUserNotificationAsync(store.OwnerUserId, note.Id, note.TitleEn, note.TitleAr, ct);
            }

            await realtimeNotifier.NotifyCatalogUpdatedAsync("vendor-status", store.Id, ct);
        }

        return new AdminVendorDto(
            store.Id,
            store.Slug.Value,
            store.NameEn,
            store.NameAr,
            store.Status,
            store.CommissionRate,
            store.CreatedAtUtc,
            store.ApprovedAtUtc,
            store.OriginCity,
            store.IsAcceptingOrders);
    }
}

public sealed record AdminUserDto(
    Guid Id,
    string Email,
    string FullName,
    UserRole Role,
    bool IsActive,
    string? PhoneNumber,
    bool HasGoogleLinked,
    DateTimeOffset CreatedAtUtc);

public sealed record GetAdminUsersQuery : IQuery<IReadOnlyList<AdminUserDto>>;

internal sealed class GetAdminUsersHandler(
    ICurrentUserService currentUser,
    IUserRepository users) : IQueryHandler<GetAdminUsersQuery, IReadOnlyList<AdminUserDto>>
{
    public async Task<IReadOnlyList<AdminUserDto>> HandleAsync(GetAdminUsersQuery query, CancellationToken ct)
    {
        currentUser.RequireRole(UserRole.Admin);
        var list = await users.ListAllAsync(ct);
        return list.Select(u => new AdminUserDto(
            u.Id,
            u.Email,
            u.FullName,
            u.Role,
            u.IsActive,
            u.PhoneNumber,
            !string.IsNullOrWhiteSpace(u.GoogleSubject),
            u.CreatedAtUtc)).ToList();
    }
}

public sealed record SetUserActiveCommand(Guid UserId, bool IsActive) : ICommand<AdminUserDto>;

internal sealed class SetUserActiveHandler(
    ICurrentUserService currentUser,
    IUserRepository users,
    IRefreshTokenRepository refreshTokens,
    IUnitOfWork unitOfWork,
    IClock clock) : ICommandHandler<SetUserActiveCommand, AdminUserDto>
{
    public async Task<AdminUserDto> HandleAsync(SetUserActiveCommand command, CancellationToken ct)
    {
        currentUser.RequireRole(UserRole.Admin);
        var actingId = currentUser.RequireUserId();
        if (actingId == command.UserId && !command.IsActive)
        {
            throw new DomainRuleViolationException("CANNOT_SUSPEND_SELF", "You cannot deactivate your own Admin account.");
        }

        var user = await users.GetByIdAsync(command.UserId, ct)
            ?? throw new NotFoundAppException("USER_NOT_FOUND", "User account not found.");

        if (command.IsActive) user.Activate();
        else
        {
            user.Deactivate();
            await refreshTokens.RevokeAllForUserAsync(user.Id, clock.UtcNow, ct);
        }

        await unitOfWork.SaveChangesAsync(ct);
        return new AdminUserDto(
            user.Id, user.Email, user.FullName, user.Role, user.IsActive, user.PhoneNumber,
            !string.IsNullOrWhiteSpace(user.GoogleSubject), user.CreatedAtUtc);
    }
}

public sealed record AdminProductDto(
    Guid Id,
    string Sku,
    string NameEn,
    string NameAr,
    string Category,
    decimal Price,
    int AvailableQuantity,
    int ReservedQuantity,
    bool IsActive,
    string VendorNameEn,
    string VendorNameAr,
    string ImageUrl);

public sealed record GetAdminCatalogQuery : IQuery<IReadOnlyList<AdminProductDto>>;

internal sealed class GetAdminCatalogHandler(
    ICurrentUserService currentUser,
    IProductRepository products,
    IVendorStoreRepository stores,
    IInventoryRepository inventories) : IQueryHandler<GetAdminCatalogQuery, IReadOnlyList<AdminProductDto>>
{
    public async Task<IReadOnlyList<AdminProductDto>> HandleAsync(GetAdminCatalogQuery query, CancellationToken ct)
    {
        currentUser.RequireRole(UserRole.Admin);
        var allProducts = await products.ListAllAsync(ct);
        var storeMap = (await stores.ListAllAsync(null, ct)).ToDictionary(s => s.Id);
        var invMap = (await inventories.GetByProductIdsAsync(allProducts.Select(p => p.Id).ToList(), ct))
            .ToDictionary(i => i.ProductId);

        return allProducts.Select(p =>
        {
            storeMap.TryGetValue(p.VendorStoreId, out var s);
            invMap.TryGetValue(p.Id, out var inv);
            return new AdminProductDto(
                p.Id,
                p.Sku.Value,
                p.NameEn,
                p.NameAr,
                p.Category,
                p.Price.Amount,
                inv?.AvailableQuantity ?? 0,
                inv?.ReservedQuantity ?? 0,
                p.IsActive,
                s?.NameEn ?? "Studio",
                s?.NameAr ?? "متجر",
                p.ImageUrl);
        }).ToList();
    }
}

public sealed record AdminModerateProductCommand(Guid ProductId, bool IsActive) : ICommand<AdminProductDto>;

internal sealed class AdminModerateProductHandler(
    ICurrentUserService currentUser,
    IProductRepository products,
    IVendorStoreRepository stores,
    IInventoryRepository inventories,
    INotificationRepository notifications,
    IUnitOfWork unitOfWork,
    IClock clock,
    IRealtimeNotifier? realtimeNotifier = null) : ICommandHandler<AdminModerateProductCommand, AdminProductDto>
{
    public async Task<AdminProductDto> HandleAsync(AdminModerateProductCommand command, CancellationToken ct)
    {
        currentUser.RequireRole(UserRole.Admin);
        var product = await products.GetByIdAsync(command.ProductId, ct)
            ?? throw new NotFoundAppException("PRODUCT_NOT_FOUND", "Product not found.");

        var now = clock.UtcNow;
        if (command.IsActive) product.Activate(now);
        else product.Deactivate(now);

        var store = await stores.GetByIdAsync(product.VendorStoreId, ct);
        UserNotification? modNote = null;
        if (store is not null)
        {
            modNote = UserNotification.Create(
                store.OwnerUserId,
                command.IsActive ? $"Product Listed · {product.Sku.Value}" : $"Product Delisted · {product.Sku.Value}",
                command.IsActive ? $"تم إعادة نشر المنتج · {product.Sku.Value}" : $"تم إيقاف المنتج · {product.Sku.Value}",
                command.IsActive ? "Admin restored this product to public catalog." : "Admin temporarily hid this product during catalog moderation.",
                command.IsActive ? "أعادت الإدارة نشر هذا المنتج في المتجر العام." : "أوقفت الإدارة عرض هذا المنتج مؤقتاً للمراجعة.",
                NotificationCategory.Governance,
                "/vendor",
                now);
            await notifications.AddAsync(modNote, ct);
        }

        await unitOfWork.SaveChangesAsync(ct);

        if (realtimeNotifier is not null)
        {
            if (modNote is not null)
            {
                await realtimeNotifier.NotifyUserNotificationAsync(modNote.UserId, modNote.Id, modNote.TitleEn, modNote.TitleAr, ct);
            }

            await realtimeNotifier.NotifyCatalogUpdatedAsync("product-moderation", product.Id, ct);
        }
        var inv = await inventories.GetByProductIdAsync(product.Id, ct);
        return new AdminProductDto(
            product.Id, product.Sku.Value, product.NameEn, product.NameAr, product.Category,
            product.Price.Amount, inv?.AvailableQuantity ?? 0, inv?.ReservedQuantity ?? 0,
            product.IsActive, store?.NameEn ?? "Studio", store?.NameAr ?? "متجر", product.ImageUrl);
    }
}

public sealed record AdminOrderSummaryDto(
    MasterOrderDto Order,
    string CustomerName,
    string CustomerEmail);

public sealed record GetAdminOrdersQuery : IQuery<IReadOnlyList<AdminOrderSummaryDto>>;

internal sealed class GetAdminOrdersHandler(
    ICurrentUserService currentUser,
    IOrderRepository orders,
    IVendorStoreRepository stores,
    IUserRepository users) : IQueryHandler<GetAdminOrdersQuery, IReadOnlyList<AdminOrderSummaryDto>>
{
    public async Task<IReadOnlyList<AdminOrderSummaryDto>> HandleAsync(GetAdminOrdersQuery query, CancellationToken ct)
    {
        currentUser.RequireRole(UserRole.Admin);
        var recent = await orders.ListRecentAsync(50, ct);
        var storeMap = (await stores.ListAllAsync(null, ct)).ToDictionary(s => s.Id);
        var userMap = (await users.ListAllAsync(ct)).ToDictionary(u => u.Id);

        return recent.Select(o =>
        {
            userMap.TryGetValue(o.CustomerId, out var cust);
            return new AdminOrderSummaryDto(
                OrderMapper.Map(o, storeMap),
                cust?.FullName ?? "Customer",
                cust?.Email ?? "unknown");
        }).ToList();
    }
}

public sealed record CouponDto(
    Guid Id,
    string Code,
    CouponDiscountType DiscountType,
    decimal DiscountValue,
    decimal MinimumOrderAmount,
    int MaxUses,
    int TimesUsed,
    bool IsActive,
    DateTimeOffset? ExpiresAtUtc);

public sealed record GetAdminCouponsQuery : IQuery<IReadOnlyList<CouponDto>>;

internal sealed class GetAdminCouponsHandler(
    ICurrentUserService currentUser,
    ICouponRepository coupons) : IQueryHandler<GetAdminCouponsQuery, IReadOnlyList<CouponDto>>
{
    public async Task<IReadOnlyList<CouponDto>> HandleAsync(GetAdminCouponsQuery query, CancellationToken ct)
    {
        currentUser.RequireRole(UserRole.Admin);
        var list = await coupons.ListAllAsync(ct);
        return list.Select(c => new CouponDto(
            c.Id, c.Code, c.DiscountType, c.DiscountValue, c.MinimumOrderAmount, c.MaxUses, c.TimesUsed, c.IsActive, c.ExpiresAtUtc)).ToList();
    }
}

public sealed record CreateCouponCommand(
    string Code,
    CouponDiscountType DiscountType,
    decimal DiscountValue,
    decimal MinimumOrderAmount,
    int MaxUses,
    int ValidDays = 90) : ICommand<CouponDto>;

public sealed class CreateCouponValidator : AbstractValidator<CreateCouponCommand>
{
    public CreateCouponValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MinimumLength(3).MaximumLength(32);
        RuleFor(x => x.DiscountValue).GreaterThan(0m);
        RuleFor(x => x.MinimumOrderAmount).GreaterThanOrEqualTo(0m);
        RuleFor(x => x.MaxUses).GreaterThanOrEqualTo(1);
        RuleFor(x => x.ValidDays).InclusiveBetween(1, 3650);
    }
}

internal sealed class CreateCouponHandler(
    ICurrentUserService currentUser,
    ICouponRepository coupons,
    IUnitOfWork unitOfWork,
    IClock clock) : ICommandHandler<CreateCouponCommand, CouponDto>
{
    public async Task<CouponDto> HandleAsync(CreateCouponCommand command, CancellationToken ct)
    {
        currentUser.RequireRole(UserRole.Admin);
        var normalized = command.Code.Trim().ToUpperInvariant();
        if (await coupons.GetByCodeAsync(normalized, ct) is not null)
        {
            throw new ConflictAppException("COUPON_EXISTS", $"Promo code '{normalized}' already exists.");
        }

        var now = clock.UtcNow;
        var coupon = Coupon.Create(
            normalized,
            command.DiscountType,
            command.DiscountValue,
            command.MinimumOrderAmount,
            command.MaxUses,
            now.AddDays(Math.Max(1, command.ValidDays)),
            now);

        await coupons.AddAsync(coupon, ct);
        await unitOfWork.SaveChangesAsync(ct);

        return new CouponDto(
            coupon.Id, coupon.Code, coupon.DiscountType, coupon.DiscountValue,
            coupon.MinimumOrderAmount, coupon.MaxUses, coupon.TimesUsed, coupon.IsActive, coupon.ExpiresAtUtc);
    }
}

public sealed record ToggleCouponCommand(Guid CouponId, bool IsActive) : ICommand<CouponDto>;

internal sealed class ToggleCouponHandler(
    ICurrentUserService currentUser,
    ICouponRepository coupons,
    IUnitOfWork unitOfWork,
    IRealtimeNotifier? realtimeNotifier = null) : ICommandHandler<ToggleCouponCommand, CouponDto>
{
    public async Task<CouponDto> HandleAsync(ToggleCouponCommand command, CancellationToken ct)
    {
        currentUser.RequireRole(UserRole.Admin);
        var coupon = await coupons.GetByIdAsync(command.CouponId, ct)
            ?? throw new NotFoundAppException("COUPON_NOT_FOUND", "Promo code not found.");

        coupon.ToggleActive(command.IsActive);
        await unitOfWork.SaveChangesAsync(ct);

        if (realtimeNotifier is not null)
        {
            await realtimeNotifier.NotifyPublicConfigUpdatedAsync("coupon-toggle", ct);
        }

        return new CouponDto(
            coupon.Id, coupon.Code, coupon.DiscountType, coupon.DiscountValue,
            coupon.MinimumOrderAmount, coupon.MaxUses, coupon.TimesUsed, coupon.IsActive, coupon.ExpiresAtUtc);
    }
}

public sealed record PlatformSettingsDto(
    decimal DefaultCommissionRate,
    int ReservationTimeoutMinutes,
    decimal UsdToEgpRate,
    string SupportEmail,
    string AnnouncementEn,
    string AnnouncementAr,
    bool AnnouncementEnabled,
    bool MaintenanceModeEnabled = false,
    bool RegistrationOpen = true,
    bool ReviewsEnabled = true,
    bool PromoCodesEnabled = true,
    bool PaymobCheckoutEnabled = true,
    bool CardSandboxEnabled = true);

public sealed record GetPlatformSettingsQuery : IQuery<PlatformSettingsDto>;

internal sealed class GetPlatformSettingsHandler(
    IPlatformSettingRepository settings,
    IClock clock) : IQueryHandler<GetPlatformSettingsQuery, PlatformSettingsDto>
{
    public async Task<PlatformSettingsDto> HandleAsync(GetPlatformSettingsQuery query, CancellationToken ct)
    {
        var cfg = await settings.GetAsync(ct) ?? PlatformSetting.CreateDefault(clock.UtcNow);
        return AdminSettingsMapper.Map(cfg);
    }
}

public sealed record UpdatePlatformSettingsCommand(
    decimal DefaultCommissionRate,
    int ReservationTimeoutMinutes,
    decimal UsdToEgpRate,
    string SupportEmail,
    string AnnouncementEn,
    string AnnouncementAr,
    bool AnnouncementEnabled,
    bool? MaintenanceModeEnabled = null,
    bool? RegistrationOpen = null,
    bool? ReviewsEnabled = null,
    bool? PromoCodesEnabled = null,
    bool? PaymobCheckoutEnabled = null,
    bool? CardSandboxEnabled = null) : ICommand<PlatformSettingsDto>;

public sealed class UpdatePlatformSettingsValidator : AbstractValidator<UpdatePlatformSettingsCommand>
{
    public UpdatePlatformSettingsValidator()
    {
        RuleFor(x => x.DefaultCommissionRate).InclusiveBetween(0m, 0.50m);
        RuleFor(x => x.ReservationTimeoutMinutes).InclusiveBetween(5, 120);
        RuleFor(x => x.UsdToEgpRate).GreaterThan(0m);
        RuleFor(x => x.SupportEmail).NotEmpty().EmailAddress().MaximumLength(160);
        RuleFor(x => x.AnnouncementEn).MaximumLength(300);
        RuleFor(x => x.AnnouncementAr).MaximumLength(300);
    }
}

internal sealed class UpdatePlatformSettingsHandler(
    ICurrentUserService currentUser,
    IPlatformSettingRepository settings,
    IUnitOfWork unitOfWork,
    IClock clock,
    IRealtimeNotifier? realtimeNotifier = null) : ICommandHandler<UpdatePlatformSettingsCommand, PlatformSettingsDto>
{
    public async Task<PlatformSettingsDto> HandleAsync(UpdatePlatformSettingsCommand command, CancellationToken ct)
    {
        currentUser.RequireRole(UserRole.Admin);
        var now = clock.UtcNow;
        var cfg = await settings.GetAsync(ct);
        if (cfg is null)
        {
            cfg = PlatformSetting.CreateDefault(now);
            await settings.AddAsync(cfg, ct);
        }

        cfg.Update(
            command.DefaultCommissionRate,
            command.ReservationTimeoutMinutes,
            command.UsdToEgpRate,
            command.SupportEmail,
            command.AnnouncementEn,
            command.AnnouncementAr,
            command.AnnouncementEnabled,
            now);

        if (command.MaintenanceModeEnabled.HasValue || command.RegistrationOpen.HasValue ||
            command.ReviewsEnabled.HasValue || command.PromoCodesEnabled.HasValue ||
            command.PaymobCheckoutEnabled.HasValue || command.CardSandboxEnabled.HasValue)
        {
            cfg.UpdateRuntimeSwitches(
                command.MaintenanceModeEnabled ?? cfg.MaintenanceModeEnabled,
                command.RegistrationOpen ?? cfg.RegistrationOpen,
                command.ReviewsEnabled ?? cfg.ReviewsEnabled,
                command.PromoCodesEnabled ?? cfg.PromoCodesEnabled,
                command.PaymobCheckoutEnabled ?? cfg.PaymobCheckoutEnabled,
                command.CardSandboxEnabled ?? cfg.CardSandboxEnabled,
                command.AnnouncementEnabled,
                now);
        }

        await unitOfWork.SaveChangesAsync(ct);

        if (realtimeNotifier is not null)
        {
            await realtimeNotifier.NotifyPublicConfigUpdatedAsync("platform-settings", ct);
        }

        return AdminSettingsMapper.Map(cfg);
    }
}

public sealed record BroadcastSystemNotificationCommand(
    string TitleEn,
    string TitleAr,
    string MessageEn,
    string MessageAr,
    string TargetScope = "All") : ICommand<int>;

public sealed class BroadcastSystemNotificationValidator : AbstractValidator<BroadcastSystemNotificationCommand>
{
    public BroadcastSystemNotificationValidator()
    {
        RuleFor(x => x.TitleEn).NotEmpty().MaximumLength(160);
        RuleFor(x => x.TitleAr).NotEmpty().MaximumLength(160);
        RuleFor(x => x.MessageEn).NotEmpty().MaximumLength(500);
        RuleFor(x => x.MessageAr).NotEmpty().MaximumLength(500);
        RuleFor(x => x.TargetScope).NotEmpty().MaximumLength(32);
    }
}

internal sealed class BroadcastSystemNotificationHandler(
    ICurrentUserService currentUser,
    IUserRepository users,
    INotificationRepository notifications,
    IRealtimeNotifier realtimeNotifier,
    IUnitOfWork unitOfWork,
    IClock clock) : ICommandHandler<BroadcastSystemNotificationCommand, int>
{
    public async Task<int> HandleAsync(BroadcastSystemNotificationCommand command, CancellationToken ct)
    {
        currentUser.RequireRole(UserRole.Admin);
        var allUsers = (await users.ListAllAsync(ct)).Where(u => u.IsActive);

        var targets = command.TargetScope.Trim().ToLowerInvariant() switch
        {
            "customers" => allUsers.Where(u => u.Role == UserRole.Customer).ToList(),
            "vendors" => allUsers.Where(u => u.Role == UserRole.Vendor).ToList(),
            "admins" => allUsers.Where(u => u.Role == UserRole.Admin).ToList(),
            _ => allUsers.ToList()
        };

        var now = clock.UtcNow;
        var created = new List<UserNotification>(targets.Count);
        foreach (var u in targets)
        {
            var note = UserNotification.Create(
                u.Id,
                command.TitleEn,
                command.TitleAr,
                command.MessageEn,
                command.MessageAr,
                NotificationCategory.Account,
                "/",
                now);
            await notifications.AddAsync(note, ct);
            created.Add(note);
        }

        await unitOfWork.SaveChangesAsync(ct);

        foreach (var note in created)
        {
            await realtimeNotifier.NotifyUserNotificationAsync(note.UserId, note.Id, note.TitleEn, note.TitleAr, ct);
        }

        if (command.TargetScope.Trim().Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            await realtimeNotifier.NotifySystemAnnouncementAsync(
                command.TitleEn,
                command.TitleAr,
                command.MessageEn,
                command.MessageAr,
                "broadcast",
                ct);
        }

        return created.Count;
    }
}

internal static class AdminSettingsMapper
{
    public static PlatformSettingsDto Map(PlatformSetting cfg) =>
        new(
            cfg.DefaultCommissionRate,
            cfg.ReservationTimeoutMinutes,
            cfg.UsdToEgpRate,
            cfg.SupportEmail,
            cfg.AnnouncementEn,
            cfg.AnnouncementAr,
            cfg.AnnouncementEnabled,
            cfg.MaintenanceModeEnabled,
            cfg.RegistrationOpen,
            cfg.ReviewsEnabled,
            cfg.PromoCodesEnabled,
            cfg.PaymobCheckoutEnabled,
            cfg.CardSandboxEnabled);
}

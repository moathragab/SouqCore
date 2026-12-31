using FluentValidation;
using SouqCore.Application.Abstractions;
using SouqCore.Application.Common;
using SouqCore.Application.Features.Catalog;
using SouqCore.Domain.Common;
using SouqCore.Domain.Entities;
using SouqCore.Domain.Enums;

namespace SouqCore.Application.Features.Account;

public sealed record CustomerAddressDto(
    Guid Id,
    string Label,
    string RecipientName,
    string Phone,
    string City,
    string StreetAddress,
    string? PostalCode,
    bool IsDefault);

public sealed record AccountSettingsDto(
    Guid Id,
    string Email,
    string FullName,
    UserRole Role,
    string? PhoneNumber,
    string PreferredLanguage,
    bool NotifyOrderUpdates,
    bool NotifyPromotions,
    bool HasGoogleLinked,
    bool HasPassword,
    DateTimeOffset CreatedAtUtc,
    IReadOnlyList<CustomerAddressDto> Addresses);

public sealed record GetAccountSettingsQuery : IQuery<AccountSettingsDto>;

internal sealed class GetAccountSettingsHandler(
    ICurrentUserService currentUser,
    IUserRepository users,
    ICustomerAddressRepository addresses) : IQueryHandler<GetAccountSettingsQuery, AccountSettingsDto>
{
    public async Task<AccountSettingsDto> HandleAsync(GetAccountSettingsQuery query, CancellationToken ct)
    {
        var userId = currentUser.RequireUserId();
        var user = await users.GetByIdAsync(userId, ct)
            ?? throw new UnauthorizedAppException("USER_NOT_FOUND", "Authenticated user not found.");

        var addrList = await addresses.ListByUserAsync(userId, ct);
        return AccountMapper.Map(user, addrList);
    }
}

public sealed record UpdateAccountSettingsCommand(
    string FullName,
    string? PhoneNumber,
    string PreferredLanguage,
    bool NotifyOrderUpdates,
    bool NotifyPromotions) : ICommand<AccountSettingsDto>;

public sealed class UpdateAccountSettingsValidator : AbstractValidator<UpdateAccountSettingsCommand>
{
    public UpdateAccountSettingsValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(120);
        RuleFor(x => x.PhoneNumber).MaximumLength(40).When(x => !string.IsNullOrWhiteSpace(x.PhoneNumber));
        RuleFor(x => x.PreferredLanguage).Must(l => l is "en" or "ar");
    }
}

internal sealed class UpdateAccountSettingsHandler(
    ICurrentUserService currentUser,
    IUserRepository users,
    ICustomerAddressRepository addresses,
    IUnitOfWork unitOfWork) : ICommandHandler<UpdateAccountSettingsCommand, AccountSettingsDto>
{
    public async Task<AccountSettingsDto> HandleAsync(UpdateAccountSettingsCommand command, CancellationToken ct)
    {
        var userId = currentUser.RequireUserId();
        var user = await users.GetByIdAsync(userId, ct)
            ?? throw new UnauthorizedAppException("USER_NOT_FOUND", "Authenticated user not found.");

        user.UpdateSettings(
            command.FullName,
            command.PhoneNumber,
            command.PreferredLanguage,
            command.NotifyOrderUpdates,
            command.NotifyPromotions);

        await unitOfWork.SaveChangesAsync(ct);
        var addrList = await addresses.ListByUserAsync(userId, ct);
        return AccountMapper.Map(user, addrList);
    }
}

public sealed record ChangePasswordCommand(string CurrentPassword, string NewPassword) : ICommand<bool>;

public sealed class ChangePasswordValidator : AbstractValidator<ChangePasswordCommand>
{
    public ChangePasswordValidator()
    {
        RuleFor(x => x.NewPassword)
            .NotEmpty()
            .MinimumLength(8)
            .MaximumLength(120)
            .Matches("[A-Z]").WithMessage("Password must contain an uppercase letter.")
            .Matches("[a-z]").WithMessage("Password must contain a lowercase letter.")
            .Matches("[0-9]").WithMessage("Password must contain a digit.");
    }
}

internal sealed class ChangePasswordHandler(
    ICurrentUserService currentUser,
    IUserRepository users,
    IPasswordHasher passwordHasher,
    IRefreshTokenRepository refreshTokens,
    INotificationRepository notifications,
    IRealtimeNotifier realtimeNotifier,
    IUnitOfWork unitOfWork,
    IClock clock) : ICommandHandler<ChangePasswordCommand, bool>
{
    public async Task<bool> HandleAsync(ChangePasswordCommand command, CancellationToken ct)
    {
        var userId = currentUser.RequireUserId();
        var user = await users.GetByIdAsync(userId, ct)
            ?? throw new UnauthorizedAppException("USER_NOT_FOUND", "Authenticated user not found.");

        if (!string.IsNullOrEmpty(user.PasswordHash))
        {
            if (string.IsNullOrWhiteSpace(command.CurrentPassword) || !passwordHasher.Verify(command.CurrentPassword, user.PasswordHash))
            {
                throw new UnauthorizedAppException("INVALID_CREDENTIALS", "Current password is incorrect.");
            }
        }

        var now = clock.UtcNow;
        user.ChangePasswordHash(passwordHasher.Hash(command.NewPassword));
        await refreshTokens.RevokeAllForUserAsync(userId, now, ct);

        var note = UserNotification.Create(
            userId,
            "Password Updated",
            "تم تحديث كلمة المرور",
            "Your account password was updated successfully.",
            "تم تغيير كلمة مرور حسابك بنجاح.",
            NotificationCategory.Account,
            "/account",
            now);
        await notifications.AddAsync(note, ct);
        await unitOfWork.SaveChangesAsync(ct);
        await realtimeNotifier.NotifyUserNotificationAsync(userId, note.Id, note.TitleEn, note.TitleAr, ct);
        return true;
    }
}

public sealed record SaveCustomerAddressCommand(
    Guid? AddressId,
    string Label,
    string RecipientName,
    string Phone,
    string City,
    string StreetAddress,
    string? PostalCode,
    bool IsDefault) : ICommand<IReadOnlyList<CustomerAddressDto>>;

public sealed class SaveCustomerAddressValidator : AbstractValidator<SaveCustomerAddressCommand>
{
    public SaveCustomerAddressValidator()
    {
        RuleFor(x => x.Label).NotEmpty().MaximumLength(40);
        RuleFor(x => x.RecipientName).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Phone).MaximumLength(40);
        RuleFor(x => x.City).NotEmpty().MaximumLength(100);
        RuleFor(x => x.StreetAddress).NotEmpty().MaximumLength(250);
        RuleFor(x => x.PostalCode).MaximumLength(20).When(x => !string.IsNullOrWhiteSpace(x.PostalCode));
    }
}

internal sealed class SaveCustomerAddressHandler(
    ICurrentUserService currentUser,
    ICustomerAddressRepository addresses,
    IUnitOfWork unitOfWork,
    IClock clock) : ICommandHandler<SaveCustomerAddressCommand, IReadOnlyList<CustomerAddressDto>>
{
    public async Task<IReadOnlyList<CustomerAddressDto>> HandleAsync(SaveCustomerAddressCommand command, CancellationToken ct)
    {
        var userId = currentUser.RequireUserId();
        var existing = await addresses.ListByUserAsync(userId, ct);

        if (command.IsDefault)
        {
            foreach (var addr in existing)
            {
                addr.SetDefault(false);
            }
        }

        if (command.AddressId.HasValue)
        {
            var target = existing.FirstOrDefault(a => a.Id == command.AddressId.Value)
                ?? throw new NotFoundAppException("ADDRESS_NOT_FOUND", "Shipping address not found.");
            target.Update(
                command.Label,
                command.RecipientName,
                command.Phone,
                command.City,
                command.StreetAddress,
                command.PostalCode,
                command.IsDefault || existing.Count == 1);
        }
        else
        {
            var makeDefault = command.IsDefault || existing.Count == 0;
            var created = CustomerAddress.Create(
                userId,
                command.Label,
                command.RecipientName,
                command.Phone,
                command.City,
                command.StreetAddress,
                command.PostalCode,
                makeDefault,
                clock.UtcNow);
            await addresses.AddAsync(created, ct);
        }

        await unitOfWork.SaveChangesAsync(ct);
        var updated = await addresses.ListByUserAsync(userId, ct);
        return updated.Select(AccountMapper.MapAddress).ToList();
    }
}

public sealed record DeleteCustomerAddressCommand(Guid AddressId) : ICommand<IReadOnlyList<CustomerAddressDto>>;

internal sealed class DeleteCustomerAddressHandler(
    ICurrentUserService currentUser,
    ICustomerAddressRepository addresses,
    IUnitOfWork unitOfWork) : ICommandHandler<DeleteCustomerAddressCommand, IReadOnlyList<CustomerAddressDto>>
{
    public async Task<IReadOnlyList<CustomerAddressDto>> HandleAsync(DeleteCustomerAddressCommand command, CancellationToken ct)
    {
        var userId = currentUser.RequireUserId();
        var target = await addresses.GetByIdAsync(command.AddressId, ct)
            ?? throw new NotFoundAppException("ADDRESS_NOT_FOUND", "Shipping address not found.");

        if (target.UserId != userId)
        {
            throw new ForbiddenAppException("ADDRESS_OWNERSHIP_DENIED", "You cannot delete another user's address.");
        }

        await addresses.DeleteAsync(target, ct);
        await unitOfWork.SaveChangesAsync(ct);

        var remaining = await addresses.ListByUserAsync(userId, ct);
        if (remaining.Count > 0 && remaining.All(a => !a.IsDefault))
        {
            remaining[0].SetDefault(true);
            await unitOfWork.SaveChangesAsync(ct);
        }

        return remaining.Select(AccountMapper.MapAddress).ToList();
    }
}

public sealed record WishlistToggleResult(Guid ProductId, bool IsWishlisted);

public sealed record GetWishlistQuery : IQuery<IReadOnlyList<ProductSummaryDto>>;

internal sealed class GetWishlistHandler(
    ICurrentUserService currentUser,
    IWishlistRepository wishlist,
    IProductRepository products,
    IVendorStoreRepository stores,
    IInventoryRepository inventories,
    IProductReviewRepository reviews) : IQueryHandler<GetWishlistQuery, IReadOnlyList<ProductSummaryDto>>
{
    public async Task<IReadOnlyList<ProductSummaryDto>> HandleAsync(GetWishlistQuery query, CancellationToken ct)
    {
        currentUser.RequireRole(UserRole.Customer);
        var userId = currentUser.RequireUserId();

        var saved = await wishlist.ListByUserAsync(userId, ct);
        if (saved.Count == 0) return [];

        var productIds = saved.Select(w => w.ProductId).Distinct().ToList();
        var productMap = (await products.GetByIdsAsync(productIds, ct))
            .Where(p => p.IsActive)
            .ToDictionary(p => p.Id);
        var storeMap = (await stores.ListAllAsync(VendorStatus.Approved, ct)).ToDictionary(s => s.Id);
        var invMap = (await inventories.GetByProductIdsAsync(productIds, ct)).ToDictionary(i => i.ProductId);
        var reviewList = await reviews.ListByProductsAsync(productIds, ct);
        var reviewStats = reviewList
            .GroupBy(r => r.ProductId)
            .ToDictionary(g => g.Key, g => (Avg: Math.Round(g.Average(x => x.Rating), 1), Count: g.Count()));

        var list = new List<ProductSummaryDto>(saved.Count);
        foreach (var entry in saved)
        {
            if (!productMap.TryGetValue(entry.ProductId, out var p)) continue;
            if (!storeMap.TryGetValue(p.VendorStoreId, out var s)) continue;
            invMap.TryGetValue(p.Id, out var inv);
            reviewStats.TryGetValue(p.Id, out var stats);

            list.Add(new ProductSummaryDto(
                p.Id,
                s.Id,
                s.NameEn,
                s.NameAr,
                p.Sku.Value,
                p.NameEn,
                p.NameAr,
                p.Category,
                p.Price.Amount,
                p.Price.Currency,
                p.ImageUrl,
                inv?.AvailableQuantity ?? 0,
                inv?.ReservedQuantity ?? 0,
                inv?.IsLowStock ?? true,
                stats.Avg,
                stats.Count));
        }

        return list;
    }
}

public sealed record ToggleWishlistCommand(Guid ProductId) : ICommand<WishlistToggleResult>;

internal sealed class ToggleWishlistHandler(
    ICurrentUserService currentUser,
    IWishlistRepository wishlist,
    IProductRepository products,
    IUnitOfWork unitOfWork,
    IClock clock) : ICommandHandler<ToggleWishlistCommand, WishlistToggleResult>
{
    public async Task<WishlistToggleResult> HandleAsync(ToggleWishlistCommand command, CancellationToken ct)
    {
        currentUser.RequireRole(UserRole.Customer);
        var userId = currentUser.RequireUserId();

        var existing = await wishlist.GetAsync(userId, command.ProductId, ct);
        if (existing is not null)
        {
            await wishlist.DeleteAsync(existing, ct);
            await unitOfWork.SaveChangesAsync(ct);
            return new WishlistToggleResult(command.ProductId, IsWishlisted: false);
        }

        var product = await products.GetByIdAsync(command.ProductId, ct)
            ?? throw new NotFoundAppException("PRODUCT_NOT_FOUND", "Product not found.");
        if (!product.IsActive)
        {
            throw new NotFoundAppException("PRODUCT_NOT_FOUND", "Product is no longer active.");
        }

        await wishlist.AddAsync(WishlistItem.Create(userId, command.ProductId, clock.UtcNow), ct);
        await unitOfWork.SaveChangesAsync(ct);
        return new WishlistToggleResult(command.ProductId, IsWishlisted: true);
    }
}

public sealed record ProductReviewDto(
    Guid Id,
    Guid ProductId,
    Guid CustomerId,
    string AuthorName,
    int Rating,
    string Title,
    string Comment,
    bool IsVerifiedPurchase,
    DateTimeOffset CreatedAtUtc);

public sealed record ProductReviewsSummaryDto(
    double AverageRating,
    int ReviewCount,
    IReadOnlyList<ProductReviewDto> Reviews);

public sealed record GetProductReviewsQuery(Guid ProductId) : IQuery<ProductReviewsSummaryDto>;

internal sealed class GetProductReviewsHandler(IProductReviewRepository reviews)
    : IQueryHandler<GetProductReviewsQuery, ProductReviewsSummaryDto>
{
    public async Task<ProductReviewsSummaryDto> HandleAsync(GetProductReviewsQuery query, CancellationToken ct)
    {
        var list = await reviews.ListByProductAsync(query.ProductId, ct);
        var avg = list.Count == 0 ? 0d : Math.Round(list.Average(r => r.Rating), 1);

        return new ProductReviewsSummaryDto(
            avg,
            list.Count,
            list.Select(r => new ProductReviewDto(
                r.Id, r.ProductId, r.CustomerId, r.AuthorName, r.Rating, r.Title, r.Comment, r.IsVerifiedPurchase, r.CreatedAtUtc)).ToList());
    }
}

public sealed record SubmitProductReviewCommand(
    Guid ProductId,
    int Rating,
    string Title,
    string Comment) : ICommand<ProductReviewsSummaryDto>;

public sealed class SubmitProductReviewValidator : AbstractValidator<SubmitProductReviewCommand>
{
    public SubmitProductReviewValidator()
    {
        RuleFor(x => x.ProductId).NotEmpty();
        RuleFor(x => x.Rating).InclusiveBetween(1, 5);
        RuleFor(x => x.Title).NotEmpty().MaximumLength(160);
        RuleFor(x => x.Comment).NotEmpty().MaximumLength(1200);
    }
}

internal sealed class SubmitProductReviewHandler(
    ICurrentUserService currentUser,
    IUserRepository users,
    IProductRepository products,
    IOrderRepository orders,
    IProductReviewRepository reviews,
    IUnitOfWork unitOfWork,
    IClock clock,
    IPlatformSettingRepository? settings = null,
    IRealtimeNotifier? realtimeNotifier = null) : ICommandHandler<SubmitProductReviewCommand, ProductReviewsSummaryDto>
{
    public async Task<ProductReviewsSummaryDto> HandleAsync(SubmitProductReviewCommand command, CancellationToken ct)
    {
        currentUser.RequireRole(UserRole.Customer);
        if (settings is not null)
        {
            var cfg = await settings.GetAsync(ct);
            if (cfg is { MaintenanceModeEnabled: true })
            {
                throw new ForbiddenAppException("MAINTENANCE_MODE", "Submitting reviews is temporarily paused during scheduled maintenance.");
            }
            if (cfg is { ReviewsEnabled: false })
            {
                throw new ForbiddenAppException("REVIEWS_DISABLED", "Customer reviews are currently paused.");
            }
        }

        var customerId = currentUser.RequireUserId();

        var product = await products.GetByIdAsync(command.ProductId, ct)
            ?? throw new NotFoundAppException("PRODUCT_NOT_FOUND", "Product not found.");

        var user = await users.GetByIdAsync(customerId, ct)
            ?? throw new UnauthorizedAppException("USER_NOT_FOUND", "User not found.");

        var customerOrders = await orders.ListByCustomerAsync(customerId, ct);
        var hasPurchased = customerOrders
            .Where(o => o.Status is MasterOrderStatus.Paid or MasterOrderStatus.Completed)
            .SelectMany(o => o.VendorOrders)
            .SelectMany(v => v.Items)
            .Any(i => i.ProductId == product.Id);

        var existing = await reviews.GetByProductAndCustomerAsync(product.Id, customerId, ct);
        if (existing is not null)
        {
            existing.Update(command.Rating, command.Title, command.Comment, hasPurchased);
        }
        else
        {
            var review = ProductReview.Create(
                product.Id,
                customerId,
                user.FullName,
                command.Rating,
                command.Title,
                command.Comment,
                hasPurchased,
                clock.UtcNow);
            await reviews.AddAsync(review, ct);
        }

        await unitOfWork.SaveChangesAsync(ct);

        if (realtimeNotifier is not null)
        {
            await realtimeNotifier.NotifyProductReviewsUpdatedAsync(product.Id, ct);
        }

        var list = await reviews.ListByProductAsync(product.Id, ct);
        var avg = list.Count == 0 ? 0d : Math.Round(list.Average(r => r.Rating), 1);
        return new ProductReviewsSummaryDto(
            avg,
            list.Count,
            list.Select(r => new ProductReviewDto(
                r.Id, r.ProductId, r.CustomerId, r.AuthorName, r.Rating, r.Title, r.Comment, r.IsVerifiedPurchase, r.CreatedAtUtc)).ToList());
    }
}

public sealed record UserNotificationDto(
    Guid Id,
    string TitleEn,
    string TitleAr,
    string MessageEn,
    string MessageAr,
    NotificationCategory Category,
    string? ActionUrl,
    bool IsRead,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ReadAtUtc);

public sealed record NotificationsResponseDto(int UnreadCount, IReadOnlyList<UserNotificationDto> Items);

public sealed record GetMyNotificationsQuery : IQuery<NotificationsResponseDto>;

internal sealed class GetMyNotificationsHandler(
    ICurrentUserService currentUser,
    INotificationRepository notifications) : IQueryHandler<GetMyNotificationsQuery, NotificationsResponseDto>
{
    public async Task<NotificationsResponseDto> HandleAsync(GetMyNotificationsQuery query, CancellationToken ct)
    {
        var userId = currentUser.RequireUserId();
        var items = await notifications.ListByUserAsync(userId, 50, ct);

        return new NotificationsResponseDto(
            items.Count(n => !n.IsRead),
            items.Select(n => new UserNotificationDto(
                n.Id, n.TitleEn, n.TitleAr, n.MessageEn, n.MessageAr, n.Category, n.ActionUrl, n.IsRead, n.CreatedAtUtc, n.ReadAtUtc)).ToList());
    }
}

public sealed record MarkNotificationReadCommand(Guid NotificationId) : ICommand<bool>;

internal sealed class MarkNotificationReadHandler(
    ICurrentUserService currentUser,
    INotificationRepository notifications,
    IUnitOfWork unitOfWork,
    IClock clock) : ICommandHandler<MarkNotificationReadCommand, bool>
{
    public async Task<bool> HandleAsync(MarkNotificationReadCommand command, CancellationToken ct)
    {
        var userId = currentUser.RequireUserId();
        var note = await notifications.GetByIdAsync(command.NotificationId, ct)
            ?? throw new NotFoundAppException("NOTIFICATION_NOT_FOUND", "Notification not found.");

        if (note.UserId != userId)
        {
            throw new ForbiddenAppException("NOTIFICATION_OWNERSHIP_DENIED", "Access denied.");
        }

        note.MarkRead(clock.UtcNow);
        await unitOfWork.SaveChangesAsync(ct);
        return true;
    }
}

public sealed record MarkAllNotificationsReadCommand : ICommand<bool>;

internal sealed class MarkAllNotificationsReadHandler(
    ICurrentUserService currentUser,
    INotificationRepository notifications,
    IUnitOfWork unitOfWork,
    IClock clock) : ICommandHandler<MarkAllNotificationsReadCommand, bool>
{
    public async Task<bool> HandleAsync(MarkAllNotificationsReadCommand command, CancellationToken ct)
    {
        var userId = currentUser.RequireUserId();
        await notifications.MarkAllReadAsync(userId, clock.UtcNow, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return true;
    }
}

public sealed record CouponPreviewDto(
    string Code,
    CouponDiscountType DiscountType,
    decimal DiscountValue,
    decimal DiscountAmountUsd,
    decimal FinalTotalUsd,
    decimal MinimumOrderAmount);

public sealed record ValidateCouponQuery(string Code, decimal SubtotalUsd) : IQuery<CouponPreviewDto>;

internal sealed class ValidateCouponHandler(
    ICouponRepository coupons,
    IClock clock,
    IPlatformSettingRepository? settings = null)
    : IQueryHandler<ValidateCouponQuery, CouponPreviewDto>
{
    public async Task<CouponPreviewDto> HandleAsync(ValidateCouponQuery query, CancellationToken ct)
    {
        if (settings is not null)
        {
            var cfg = await settings.GetAsync(ct);
            if (cfg is { PromoCodesEnabled: false })
            {
                throw new DomainRuleViolationException("PROMOS_DISABLED", "Promotional codes are currently disabled.");
            }
        }

        var normalized = (query.Code ?? string.Empty).Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            throw new DomainRuleViolationException("COUPON_CODE_REQUIRED", "Enter a promo code first.");
        }

        var coupon = await coupons.GetByCodeAsync(normalized, ct)
            ?? throw new NotFoundAppException("COUPON_NOT_FOUND", $"Promo code '{normalized}' was not found.");

        var discount = coupon.CalculateDiscountUsd(query.SubtotalUsd, clock.UtcNow);
        return new CouponPreviewDto(
            coupon.Code,
            coupon.DiscountType,
            coupon.DiscountValue,
            discount,
            Math.Max(1m, query.SubtotalUsd - discount),
            coupon.MinimumOrderAmount);
    }
}

internal static class AccountMapper
{
    public static CustomerAddressDto MapAddress(CustomerAddress a) =>
        new(a.Id, a.Label, a.RecipientName, a.Phone, a.City, a.StreetAddress, a.PostalCode, a.IsDefault);

    public static AccountSettingsDto Map(User u, IReadOnlyList<CustomerAddress> addresses) =>
        new(
            u.Id,
            u.Email,
            u.FullName,
            u.Role,
            u.PhoneNumber,
            u.PreferredLanguage,
            u.NotifyOrderUpdates,
            u.NotifyPromotions,
            !string.IsNullOrWhiteSpace(u.GoogleSubject),
            !string.IsNullOrWhiteSpace(u.PasswordHash),
            u.CreatedAtUtc,
            addresses.Select(MapAddress).ToList());
}

using Microsoft.EntityFrameworkCore;
using SouqCore.Application.Abstractions;
using SouqCore.Application.Common;
using SouqCore.Domain.Entities;
using SouqCore.Domain.Enums;
using SouqCore.Domain.ValueObjects;

namespace SouqCore.Infrastructure.Persistence;

internal sealed class EfUnitOfWork(SouqCoreDbContext db) : IUnitOfWork
{
    public async Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        try
        {
            return await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictAppException(
                "CONCURRENCY_CONFLICT",
                "Inventory or entity state changed concurrently. Please retry.");
        }
    }

    public async Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken ct = default)
    {
        if (db.Database.CurrentTransaction is not null)
        {
            return await action(ct);
        }

        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            try
            {
                var result = await action(ct);
                await tx.CommitAsync(ct);
                return result;
            }
            catch (DbUpdateConcurrencyException)
            {
                await tx.RollbackAsync(CancellationToken.None);
                throw new ConflictAppException(
                    "CONCURRENCY_CONFLICT",
                    "Inventory or entity state changed concurrently. Please retry.");
            }
            catch
            {
                await tx.RollbackAsync(CancellationToken.None);
                throw;
            }
        });
    }
}

internal sealed class EfUserRepository(SouqCoreDbContext db) : IUserRepository
{
    public Task<User?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);

    public Task<User?> GetByEmailAsync(string normalizedEmail, CancellationToken ct = default) =>
        db.Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail, ct);

    public Task<bool> ExistsByEmailAsync(string normalizedEmail, CancellationToken ct = default) =>
        db.Users.AnyAsync(u => u.Email == normalizedEmail, ct);

    public async Task<IReadOnlyList<User>> ListByRoleAsync(UserRole role, CancellationToken ct = default) =>
        await db.Users.Where(u => u.Role == role).OrderBy(u => u.CreatedAtUtc).ToListAsync(ct);

    public async Task<IReadOnlyList<User>> ListAllAsync(CancellationToken ct = default) =>
        await db.Users.OrderBy(u => u.CreatedAtUtc).ToListAsync(ct);

    public async Task AddAsync(User user, CancellationToken ct = default) =>
        await db.Users.AddAsync(user, ct);
}

internal sealed class EfRefreshTokenRepository(SouqCoreDbContext db) : IRefreshTokenRepository
{
    public Task<RefreshToken?> GetByTokenHashAsync(string tokenHash, CancellationToken ct = default) =>
        db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == tokenHash, ct);

    public async Task AddAsync(RefreshToken token, CancellationToken ct = default) =>
        await db.RefreshTokens.AddAsync(token, ct);

    public async Task RevokeAllForUserAsync(Guid userId, DateTimeOffset utcNow, CancellationToken ct = default)
    {
        var tokens = await db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAtUtc == null)
            .ToListAsync(ct);

        foreach (var token in tokens)
        {
            token.Revoke(utcNow);
        }
    }
}

internal sealed class EfVendorStoreRepository(SouqCoreDbContext db) : IVendorStoreRepository
{
    public Task<VendorStore?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        db.VendorStores.FirstOrDefaultAsync(s => s.Id == id, ct);

    public Task<VendorStore?> GetByOwnerUserIdAsync(Guid ownerUserId, CancellationToken ct = default) =>
        db.VendorStores.FirstOrDefaultAsync(s => s.OwnerUserId == ownerUserId, ct);

    public Task<bool> ExistsBySlugAsync(string slug, CancellationToken ct = default)
    {
        var normalized = Slug.Of(slug);
        return db.VendorStores.AnyAsync(s => s.Slug == normalized, ct);
    }

    public async Task<IReadOnlyList<VendorStore>> ListAllAsync(VendorStatus? statusFilter = null, CancellationToken ct = default)
    {
        var query = db.VendorStores.AsQueryable();
        if (statusFilter.HasValue)
        {
            query = query.Where(s => s.Status == statusFilter.Value);
        }

        return await query.OrderBy(s => s.CreatedAtUtc).ToListAsync(ct);
    }

    public async Task AddAsync(VendorStore store, CancellationToken ct = default) =>
        await db.VendorStores.AddAsync(store, ct);
}

internal sealed class EfProductRepository(SouqCoreDbContext db) : IProductRepository
{
    public Task<Product?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        db.Products.FirstOrDefaultAsync(p => p.Id == id, ct);

    public Task<bool> ExistsBySkuAsync(string sku, CancellationToken ct = default)
    {
        var normalized = SkuCode.Of(sku);
        return db.Products.AnyAsync(p => p.Sku == normalized, ct);
    }

    public async Task<IReadOnlyList<Product>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        ids.Count == 0 ? [] : await db.Products.Where(p => ids.Contains(p.Id)).ToListAsync(ct);

    public async Task<IReadOnlyList<Product>> ListByVendorAsync(Guid vendorStoreId, CancellationToken ct = default) =>
        await db.Products
            .Where(p => p.VendorStoreId == vendorStoreId)
            .OrderByDescending(p => p.CreatedAtUtc)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Product>> ListActiveAsync(CancellationToken ct = default) =>
        await db.Products
            .Where(p => p.IsActive)
            .OrderBy(p => p.CreatedAtUtc)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Product>> ListAllAsync(CancellationToken ct = default) =>
        await db.Products
            .OrderByDescending(p => p.CreatedAtUtc)
            .ToListAsync(ct);

    public async Task AddAsync(Product product, CancellationToken ct = default) =>
        await db.Products.AddAsync(product, ct);
}

internal sealed class EfInventoryRepository(SouqCoreDbContext db) : IInventoryRepository
{
    public Task<InventoryItem?> GetByProductIdAsync(Guid productId, CancellationToken ct = default) =>
        db.InventoryItems.FirstOrDefaultAsync(i => i.ProductId == productId, ct);

    public async Task<IReadOnlyList<InventoryItem>> GetByProductIdsAsync(IReadOnlyCollection<Guid> productIds, CancellationToken ct = default) =>
        productIds.Count == 0 ? [] : await db.InventoryItems.Where(i => productIds.Contains(i.ProductId)).ToListAsync(ct);

    public async Task AddItemAsync(InventoryItem item, CancellationToken ct = default) =>
        await db.InventoryItems.AddAsync(item, ct);

    public async Task AddReservationAsync(InventoryReservation reservation, CancellationToken ct = default) =>
        await db.InventoryReservations.AddAsync(reservation, ct);

    public async Task<IReadOnlyList<InventoryReservation>> ListByMasterOrderAsync(Guid masterOrderId, CancellationToken ct = default) =>
        await db.InventoryReservations.Where(r => r.MasterOrderId == masterOrderId).ToListAsync(ct);

    public async Task<IReadOnlyList<InventoryReservation>> ListExpiredActiveAsync(DateTimeOffset asOfUtc, CancellationToken ct = default) =>
        await db.InventoryReservations
            .Where(r => r.Status == ReservationStatus.Active && r.ExpiresAtUtc <= asOfUtc)
            .ToListAsync(ct);
}

internal sealed class EfCartRepository(SouqCoreDbContext db) : ICartRepository
{
    public Task<Cart?> GetByCustomerIdAsync(Guid customerId, CancellationToken ct = default) =>
        db.Carts.Include(c => c.Items).FirstOrDefaultAsync(c => c.CustomerId == customerId, ct);

    public async Task AddAsync(Cart cart, CancellationToken ct = default) =>
        await db.Carts.AddAsync(cart, ct);
}

internal sealed class EfOrderRepository(SouqCoreDbContext db) : IOrderRepository
{
    public Task<MasterOrder?> GetByIdAsync(Guid masterOrderId, CancellationToken ct = default) =>
        db.MasterOrders
            .Include(o => o.VendorOrders)
            .ThenInclude(v => v.Items)
            .FirstOrDefaultAsync(o => o.Id == masterOrderId, ct);

    public Task<MasterOrder?> GetByOrderNumberAsync(string orderNumber, CancellationToken ct = default) =>
        db.MasterOrders
            .Include(o => o.VendorOrders)
            .ThenInclude(v => v.Items)
            .FirstOrDefaultAsync(o => o.OrderNumber == orderNumber, ct);

    public Task<MasterOrder?> GetByIdempotencyKeyAsync(string idempotencyKey, CancellationToken ct = default) =>
        db.MasterOrders
            .Include(o => o.VendorOrders)
            .ThenInclude(v => v.Items)
            .FirstOrDefaultAsync(o => o.IdempotencyKey == idempotencyKey, ct);

    public Task<MasterOrder?> GetByPaymentIntentIdAsync(string paymentIntentId, CancellationToken ct = default) =>
        db.MasterOrders
            .Include(o => o.VendorOrders)
            .ThenInclude(v => v.Items)
            .FirstOrDefaultAsync(o => o.StripePaymentIntentId == paymentIntentId, ct);

    public Task<MasterOrder?> GetByVendorOrderIdAsync(Guid vendorOrderId, CancellationToken ct = default) =>
        db.MasterOrders
            .Include(o => o.VendorOrders)
            .ThenInclude(v => v.Items)
            .FirstOrDefaultAsync(o => o.VendorOrders.Any(v => v.Id == vendorOrderId), ct);

    public async Task<IReadOnlyList<MasterOrder>> ListByCustomerAsync(Guid customerId, CancellationToken ct = default) =>
        await db.MasterOrders
            .Include(o => o.VendorOrders)
            .ThenInclude(v => v.Items)
            .Where(o => o.CustomerId == customerId)
            .OrderByDescending(o => o.CreatedAtUtc)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<VendorOrder>> ListSubOrdersByVendorAsync(Guid vendorStoreId, CancellationToken ct = default) =>
        await db.VendorOrders
            .Include(v => v.Items)
            .Where(v => v.VendorStoreId == vendorStoreId)
            .OrderByDescending(v => v.UpdatedAtUtc)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<MasterOrder>> ListRecentAsync(int take, CancellationToken ct = default) =>
        await db.MasterOrders
            .Include(o => o.VendorOrders)
            .ThenInclude(v => v.Items)
            .OrderByDescending(o => o.CreatedAtUtc)
            .Take(take)
            .ToListAsync(ct);

    public async Task AddAsync(MasterOrder order, CancellationToken ct = default) =>
        await db.MasterOrders.AddAsync(order, ct);
}

internal sealed class EfLedgerRepository(SouqCoreDbContext db) : ILedgerRepository
{
    public async Task AddRangeAsync(IEnumerable<LedgerEntry> entries, CancellationToken ct = default) =>
        await db.LedgerEntries.AddRangeAsync(entries, ct);

    public async Task<IReadOnlyList<LedgerEntry>> ListByVendorAsync(Guid vendorStoreId, CancellationToken ct = default) =>
        await db.LedgerEntries
            .Where(e => e.VendorStoreId == vendorStoreId)
            .OrderByDescending(e => e.CreatedAtUtc)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<LedgerEntry>> ListAllAsync(CancellationToken ct = default) =>
        await db.LedgerEntries
            .OrderByDescending(e => e.CreatedAtUtc)
            .ToListAsync(ct);
}

internal sealed class EfReliabilityRepository(SouqCoreDbContext db) : IReliabilityRepository
{
    public Task<WebhookEvent?> GetWebhookEventAsync(string provider, string eventId, CancellationToken ct = default) =>
        db.WebhookEvents.FirstOrDefaultAsync(w => w.Provider == provider && w.EventId == eventId, ct);

    public async Task<IReadOnlyList<WebhookEvent>> ListRecentWebhooksAsync(int take, CancellationToken ct = default) =>
        await db.WebhookEvents
            .OrderByDescending(w => w.ProcessedAtUtc)
            .Take(take)
            .ToListAsync(ct);

    public async Task AddWebhookEventAsync(WebhookEvent evt, CancellationToken ct = default) =>
        await db.WebhookEvents.AddAsync(evt, ct);

    public Task<IdempotencyRecord?> GetIdempotencyRecordAsync(string key, CancellationToken ct = default) =>
        db.IdempotencyRecords.FirstOrDefaultAsync(r => r.Key == key, ct);

    public async Task AddIdempotencyRecordAsync(IdempotencyRecord record, CancellationToken ct = default) =>
        await db.IdempotencyRecords.AddAsync(record, ct);

    public async Task AddOutboxMessageAsync(OutboxMessage message, CancellationToken ct = default) =>
        await db.OutboxMessages.AddAsync(message, ct);

    public async Task<IReadOnlyList<OutboxMessage>> ListRecentOutboxAsync(int take, CancellationToken ct = default) =>
        await db.OutboxMessages
            .OrderByDescending(m => m.OccurredAtUtc)
            .Take(take)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<OutboxMessage>> ListPendingOutboxAsync(int take, CancellationToken ct = default) =>
        await db.OutboxMessages
            .Where(m => m.ProcessedAtUtc == null)
            .OrderBy(m => m.OccurredAtUtc)
            .Take(take)
            .ToListAsync(ct);
}

internal sealed class EfNotificationRepository(SouqCoreDbContext db) : INotificationRepository
{
    public async Task<IReadOnlyList<UserNotification>> ListByUserAsync(Guid userId, int take = 50, CancellationToken ct = default) =>
        await db.UserNotifications
            .Where(n => n.UserId == userId)
            .OrderByDescending(n => n.CreatedAtUtc)
            .Take(take)
            .ToListAsync(ct);

    public Task<UserNotification?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        db.UserNotifications.FirstOrDefaultAsync(n => n.Id == id, ct);

    public async Task AddAsync(UserNotification notification, CancellationToken ct = default) =>
        await db.UserNotifications.AddAsync(notification, ct);

    public async Task MarkAllReadAsync(Guid userId, DateTimeOffset readAtUtc, CancellationToken ct = default)
    {
        var unread = await db.UserNotifications
            .Where(n => n.UserId == userId && !n.IsRead)
            .ToListAsync(ct);
        foreach (var item in unread)
        {
            item.MarkRead(readAtUtc);
        }
    }
}

internal sealed class EfCustomerAddressRepository(SouqCoreDbContext db) : ICustomerAddressRepository
{
    public async Task<IReadOnlyList<CustomerAddress>> ListByUserAsync(Guid userId, CancellationToken ct = default) =>
        await db.CustomerAddresses
            .Where(a => a.UserId == userId)
            .OrderByDescending(a => a.IsDefault)
            .ThenByDescending(a => a.CreatedAtUtc)
            .ToListAsync(ct);

    public Task<CustomerAddress?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        db.CustomerAddresses.FirstOrDefaultAsync(a => a.Id == id, ct);

    public async Task AddAsync(CustomerAddress address, CancellationToken ct = default) =>
        await db.CustomerAddresses.AddAsync(address, ct);

    public Task DeleteAsync(CustomerAddress address, CancellationToken ct = default)
    {
        db.CustomerAddresses.Remove(address);
        return Task.CompletedTask;
    }
}

internal sealed class EfWishlistRepository(SouqCoreDbContext db) : IWishlistRepository
{
    public async Task<IReadOnlyList<WishlistItem>> ListByUserAsync(Guid userId, CancellationToken ct = default) =>
        await db.WishlistItems
            .Where(w => w.UserId == userId)
            .OrderByDescending(w => w.CreatedAtUtc)
            .ToListAsync(ct);

    public Task<WishlistItem?> GetAsync(Guid userId, Guid productId, CancellationToken ct = default) =>
        db.WishlistItems.FirstOrDefaultAsync(w => w.UserId == userId && w.ProductId == productId, ct);

    public async Task AddAsync(WishlistItem item, CancellationToken ct = default) =>
        await db.WishlistItems.AddAsync(item, ct);

    public Task DeleteAsync(WishlistItem item, CancellationToken ct = default)
    {
        db.WishlistItems.Remove(item);
        return Task.CompletedTask;
    }
}

internal sealed class EfProductReviewRepository(SouqCoreDbContext db) : IProductReviewRepository
{
    public async Task<IReadOnlyList<ProductReview>> ListByProductAsync(Guid productId, CancellationToken ct = default) =>
        await db.ProductReviews
            .Where(r => r.ProductId == productId)
            .OrderByDescending(r => r.CreatedAtUtc)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<ProductReview>> ListByProductsAsync(IReadOnlyCollection<Guid> productIds, CancellationToken ct = default) =>
        productIds.Count == 0
            ? []
            : await db.ProductReviews.Where(r => productIds.Contains(r.ProductId)).ToListAsync(ct);

    public Task<ProductReview?> GetByProductAndCustomerAsync(Guid productId, Guid customerId, CancellationToken ct = default) =>
        db.ProductReviews.FirstOrDefaultAsync(r => r.ProductId == productId && r.CustomerId == customerId, ct);

    public async Task AddAsync(ProductReview review, CancellationToken ct = default) =>
        await db.ProductReviews.AddAsync(review, ct);
}

internal sealed class EfCouponRepository(SouqCoreDbContext db) : ICouponRepository
{
    public Task<Coupon?> GetByCodeAsync(string normalizedCode, CancellationToken ct = default) =>
        db.Coupons.FirstOrDefaultAsync(c => c.Code == normalizedCode, ct);

    public Task<Coupon?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        db.Coupons.FirstOrDefaultAsync(c => c.Id == id, ct);

    public async Task<IReadOnlyList<Coupon>> ListAllAsync(CancellationToken ct = default) =>
        await db.Coupons.OrderByDescending(c => c.CreatedAtUtc).ToListAsync(ct);

    public async Task AddAsync(Coupon coupon, CancellationToken ct = default) =>
        await db.Coupons.AddAsync(coupon, ct);
}

internal sealed class EfPlatformSettingRepository(SouqCoreDbContext db) : IPlatformSettingRepository
{
    public Task<PlatformSetting?> GetAsync(CancellationToken ct = default) =>
        db.PlatformSettings.FirstOrDefaultAsync(ct);

    public async Task AddAsync(PlatformSetting setting, CancellationToken ct = default) =>
        await db.PlatformSettings.AddAsync(setting, ct);
}

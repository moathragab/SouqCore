using SouqCore.Domain.Entities;
using SouqCore.Domain.Enums;

namespace SouqCore.Application.Abstractions;

public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken ct = default);
    Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken ct = default);
}

public interface IUserRepository
{
    Task<User?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<User?> GetByEmailAsync(string normalizedEmail, CancellationToken ct = default);
    Task<bool> ExistsByEmailAsync(string normalizedEmail, CancellationToken ct = default);
    Task<IReadOnlyList<User>> ListByRoleAsync(UserRole role, CancellationToken ct = default);
    Task<IReadOnlyList<User>> ListAllAsync(CancellationToken ct = default);
    Task AddAsync(User user, CancellationToken ct = default);
}

public interface IRefreshTokenRepository
{
    Task<RefreshToken?> GetByTokenHashAsync(string tokenHash, CancellationToken ct = default);
    Task AddAsync(RefreshToken token, CancellationToken ct = default);
    Task RevokeAllForUserAsync(Guid userId, DateTimeOffset utcNow, CancellationToken ct = default);
}

public interface IVendorStoreRepository
{
    Task<VendorStore?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<VendorStore?> GetByOwnerUserIdAsync(Guid ownerUserId, CancellationToken ct = default);
    Task<bool> ExistsBySlugAsync(string slug, CancellationToken ct = default);
    Task<IReadOnlyList<VendorStore>> ListAllAsync(VendorStatus? statusFilter = null, CancellationToken ct = default);
    Task AddAsync(VendorStore store, CancellationToken ct = default);
}

public interface IProductRepository
{
    Task<Product?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<bool> ExistsBySkuAsync(string sku, CancellationToken ct = default);
    Task<IReadOnlyList<Product>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default);
    Task<IReadOnlyList<Product>> ListByVendorAsync(Guid vendorStoreId, CancellationToken ct = default);
    Task<IReadOnlyList<Product>> ListActiveAsync(CancellationToken ct = default);
    Task<IReadOnlyList<Product>> ListAllAsync(CancellationToken ct = default);
    Task AddAsync(Product product, CancellationToken ct = default);
}

public interface IInventoryRepository
{
    Task<InventoryItem?> GetByProductIdAsync(Guid productId, CancellationToken ct = default);
    Task<IReadOnlyList<InventoryItem>> GetByProductIdsAsync(IReadOnlyCollection<Guid> productIds, CancellationToken ct = default);
    Task AddItemAsync(InventoryItem item, CancellationToken ct = default);
    Task AddReservationAsync(InventoryReservation reservation, CancellationToken ct = default);
    Task<IReadOnlyList<InventoryReservation>> ListByMasterOrderAsync(Guid masterOrderId, CancellationToken ct = default);
    Task<IReadOnlyList<InventoryReservation>> ListExpiredActiveAsync(DateTimeOffset asOfUtc, CancellationToken ct = default);
}

public interface ICartRepository
{
    Task<Cart?> GetByCustomerIdAsync(Guid customerId, CancellationToken ct = default);
    Task AddAsync(Cart cart, CancellationToken ct = default);
}

public interface IOrderRepository
{
    Task<MasterOrder?> GetByIdAsync(Guid masterOrderId, CancellationToken ct = default);
    Task<MasterOrder?> GetByOrderNumberAsync(string orderNumber, CancellationToken ct = default);
    Task<MasterOrder?> GetByIdempotencyKeyAsync(string idempotencyKey, CancellationToken ct = default);
    Task<MasterOrder?> GetByPaymentIntentIdAsync(string paymentIntentId, CancellationToken ct = default);
    Task<MasterOrder?> GetByVendorOrderIdAsync(Guid vendorOrderId, CancellationToken ct = default);
    Task<IReadOnlyList<MasterOrder>> ListByCustomerAsync(Guid customerId, CancellationToken ct = default);
    Task<IReadOnlyList<VendorOrder>> ListSubOrdersByVendorAsync(Guid vendorStoreId, CancellationToken ct = default);
    Task<IReadOnlyList<MasterOrder>> ListRecentAsync(int take, CancellationToken ct = default);
    Task AddAsync(MasterOrder order, CancellationToken ct = default);
}

public interface ILedgerRepository
{
    Task AddRangeAsync(IEnumerable<LedgerEntry> entries, CancellationToken ct = default);
    Task<IReadOnlyList<LedgerEntry>> ListByVendorAsync(Guid vendorStoreId, CancellationToken ct = default);
    Task<IReadOnlyList<LedgerEntry>> ListAllAsync(CancellationToken ct = default);
}

public interface IReliabilityRepository
{
    Task<WebhookEvent?> GetWebhookEventAsync(string provider, string eventId, CancellationToken ct = default);
    Task<IReadOnlyList<WebhookEvent>> ListRecentWebhooksAsync(int take, CancellationToken ct = default);
    Task AddWebhookEventAsync(WebhookEvent evt, CancellationToken ct = default);

    Task<IdempotencyRecord?> GetIdempotencyRecordAsync(string key, CancellationToken ct = default);
    Task AddIdempotencyRecordAsync(IdempotencyRecord record, CancellationToken ct = default);

    Task AddOutboxMessageAsync(OutboxMessage message, CancellationToken ct = default);
    Task<IReadOnlyList<OutboxMessage>> ListRecentOutboxAsync(int take, CancellationToken ct = default);
    Task<IReadOnlyList<OutboxMessage>> ListPendingOutboxAsync(int take, CancellationToken ct = default);
}

public interface INotificationRepository
{
    Task<IReadOnlyList<UserNotification>> ListByUserAsync(Guid userId, int take = 50, CancellationToken ct = default);
    Task<UserNotification?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task AddAsync(UserNotification notification, CancellationToken ct = default);
    Task MarkAllReadAsync(Guid userId, DateTimeOffset readAtUtc, CancellationToken ct = default);
}

public interface ICustomerAddressRepository
{
    Task<IReadOnlyList<CustomerAddress>> ListByUserAsync(Guid userId, CancellationToken ct = default);
    Task<CustomerAddress?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task AddAsync(CustomerAddress address, CancellationToken ct = default);
    Task DeleteAsync(CustomerAddress address, CancellationToken ct = default);
}

public interface IWishlistRepository
{
    Task<IReadOnlyList<WishlistItem>> ListByUserAsync(Guid userId, CancellationToken ct = default);
    Task<WishlistItem?> GetAsync(Guid userId, Guid productId, CancellationToken ct = default);
    Task AddAsync(WishlistItem item, CancellationToken ct = default);
    Task DeleteAsync(WishlistItem item, CancellationToken ct = default);
}

public interface IProductReviewRepository
{
    Task<IReadOnlyList<ProductReview>> ListByProductAsync(Guid productId, CancellationToken ct = default);
    Task<IReadOnlyList<ProductReview>> ListByProductsAsync(IReadOnlyCollection<Guid> productIds, CancellationToken ct = default);
    Task<ProductReview?> GetByProductAndCustomerAsync(Guid productId, Guid customerId, CancellationToken ct = default);
    Task AddAsync(ProductReview review, CancellationToken ct = default);
}

public interface ICouponRepository
{
    Task<Coupon?> GetByCodeAsync(string normalizedCode, CancellationToken ct = default);
    Task<Coupon?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<Coupon>> ListAllAsync(CancellationToken ct = default);
    Task AddAsync(Coupon coupon, CancellationToken ct = default);
}

public interface IPlatformSettingRepository
{
    Task<PlatformSetting?> GetAsync(CancellationToken ct = default);
    Task AddAsync(PlatformSetting setting, CancellationToken ct = default);
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;
using SouqCore.Domain.Entities;
using SouqCore.Domain.ValueObjects;

namespace SouqCore.Infrastructure.Persistence;

public sealed class SouqCoreDbContext(DbContextOptions<SouqCoreDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<VendorStore> VendorStores => Set<VendorStore>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<InventoryItem> InventoryItems => Set<InventoryItem>();
    public DbSet<InventoryReservation> InventoryReservations => Set<InventoryReservation>();
    public DbSet<Cart> Carts => Set<Cart>();
    public DbSet<CartItem> CartItems => Set<CartItem>();
    public DbSet<MasterOrder> MasterOrders => Set<MasterOrder>();
    public DbSet<VendorOrder> VendorOrders => Set<VendorOrder>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<LedgerEntry> LedgerEntries => Set<LedgerEntry>();
    public DbSet<WebhookEvent> WebhookEvents => Set<WebhookEvent>();
    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<CustomerAddress> CustomerAddresses => Set<CustomerAddress>();
    public DbSet<WishlistItem> WishlistItems => Set<WishlistItem>();
    public DbSet<ProductReview> ProductReviews => Set<ProductReview>();
    public DbSet<UserNotification> UserNotifications => Set<UserNotification>();
    public DbSet<Coupon> Coupons => Set<Coupon>();
    public DbSet<PlatformSetting> PlatformSettings => Set<PlatformSetting>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<User>(b =>
        {
            b.ToTable("users");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Email).HasMaxLength(160).IsRequired();
            b.HasIndex(x => x.Email).IsUnique();
            b.Property(x => x.FullName).HasMaxLength(120).IsRequired();
            b.Property(x => x.PasswordHash).HasMaxLength(256).IsRequired();
            b.Property(x => x.Role).HasConversion<string>().HasMaxLength(32).IsRequired();
            b.Property(x => x.GoogleSubject).HasMaxLength(128);
            b.Property(x => x.PhoneNumber).HasMaxLength(40);
            b.Property(x => x.PreferredLanguage).HasMaxLength(8).IsRequired();
            b.HasIndex(x => x.GoogleSubject).IsUnique().HasFilter("\"GoogleSubject\" IS NOT NULL");
        });

        modelBuilder.Entity<RefreshToken>(b =>
        {
            b.ToTable("refresh_tokens");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.TokenHash).HasMaxLength(128).IsRequired();
            b.HasIndex(x => x.TokenHash).IsUnique();
            b.HasIndex(x => x.UserId);
            b.Property(x => x.ReplacedByTokenHash).HasMaxLength(128);
            b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<VendorStore>(b =>
        {
            b.ToTable("vendor_stores");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.HasIndex(x => x.OwnerUserId).IsUnique();
            b.Property(x => x.Slug)
                .HasConversion(s => s.Value, raw => Slug.Of(raw))
                .HasMaxLength(64)
                .IsRequired();
            b.HasIndex(x => x.Slug).IsUnique();
            b.Property(x => x.NameEn).HasMaxLength(120).IsRequired();
            b.Property(x => x.NameAr).HasMaxLength(120).IsRequired();
            b.Property(x => x.DescriptionEn).HasMaxLength(500);
            b.Property(x => x.DescriptionAr).HasMaxLength(500);
            b.Property(x => x.SupportEmail).HasMaxLength(160);
            b.Property(x => x.SupportPhone).HasMaxLength(40);
            b.Property(x => x.OriginCity).HasMaxLength(80);
            b.Property(x => x.LogoUrl).HasMaxLength(500);
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
            b.Property(x => x.CommissionRate).HasPrecision(5, 4);
            b.HasOne<User>().WithMany().HasForeignKey(x => x.OwnerUserId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Product>(b =>
        {
            b.ToTable("products");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Sku)
                .HasConversion(s => s.Value, raw => SkuCode.Of(raw))
                .HasMaxLength(32)
                .IsRequired();
            b.HasIndex(x => x.Sku).IsUnique();
            b.HasIndex(x => x.VendorStoreId);
            b.HasIndex(x => new { x.IsActive, x.Category });
            b.Property(x => x.NameEn).HasMaxLength(150).IsRequired();
            b.Property(x => x.NameAr).HasMaxLength(150).IsRequired();
            b.Property(x => x.Category).HasMaxLength(80).IsRequired();
            b.Property(x => x.DescriptionEn).HasMaxLength(1000);
            b.Property(x => x.DescriptionAr).HasMaxLength(1000);
            b.Property(x => x.ImageUrl).HasMaxLength(500);
            b.ComplexProperty(x => x.Price, m =>
            {
                m.Property(p => p.Amount).HasColumnName("price_amount").HasPrecision(18, 2);
                m.Property(p => p.Currency).HasColumnName("price_currency").HasMaxLength(3).IsRequired();
            });
            b.HasOne<VendorStore>().WithMany().HasForeignKey(x => x.VendorStoreId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<InventoryItem>(b =>
        {
            b.ToTable("inventory_items", t =>
            {
                t.HasCheckConstraint("ck_inventory_available_non_negative", "\"AvailableQuantity\" >= 0");
                t.HasCheckConstraint("ck_inventory_reserved_non_negative", "\"ReservedQuantity\" >= 0");
            });
            b.HasKey(x => x.ProductId);
            b.Property(x => x.RowVersion).IsRowVersion();
            b.HasOne<Product>().WithOne().HasForeignKey<InventoryItem>(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<InventoryReservation>(b =>
        {
            b.ToTable("inventory_reservations");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
            b.HasIndex(x => new { x.Status, x.ExpiresAtUtc });
            b.HasIndex(x => x.MasterOrderId);
            b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Cart>(b =>
        {
            b.ToTable("carts");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.HasIndex(x => x.CustomerId).IsUnique();
            b.HasMany(x => x.Items)
                .WithOne()
                .HasForeignKey(i => i.CartId)
                .OnDelete(DeleteBehavior.Cascade);
            b.Navigation(x => x.Items).HasField("_items").UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<CartItem>(b =>
        {
            b.ToTable("cart_items");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.HasIndex(x => new { x.CartId, x.ProductId }).IsUnique();
        });

        modelBuilder.Entity<MasterOrder>(b =>
        {
            b.ToTable("master_orders");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.OrderNumber).HasMaxLength(40).IsRequired();
            b.HasIndex(x => x.OrderNumber).IsUnique();
            b.Property(x => x.IdempotencyKey).HasMaxLength(128).IsRequired();
            b.HasIndex(x => x.IdempotencyKey).IsUnique();
            b.Property(x => x.StripePaymentIntentId).HasMaxLength(128);
            b.HasIndex(x => x.StripePaymentIntentId);
            b.HasIndex(x => new { x.CustomerId, x.CreatedAtUtc });
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
            b.Property(x => x.ShippingCity).HasMaxLength(100).IsRequired();
            b.Property(x => x.ShippingAddress).HasMaxLength(250).IsRequired();
            b.Property(x => x.CouponCode).HasMaxLength(40);
            b.Property(x => x.DiscountAmount).HasPrecision(18, 2);
            b.ComplexProperty(x => x.TotalAmount, m =>
            {
                m.Property(p => p.Amount).HasColumnName("total_amount").HasPrecision(18, 2);
                m.Property(p => p.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
            });
            b.HasMany(x => x.VendorOrders)
                .WithOne()
                .HasForeignKey(v => v.MasterOrderId)
                .OnDelete(DeleteBehavior.Cascade);
            b.Navigation(x => x.VendorOrders).HasField("_vendorOrders").UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<VendorOrder>(b =>
        {
            b.ToTable("vendor_orders");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.SubOrderNumber).HasMaxLength(48).IsRequired();
            b.HasIndex(x => x.SubOrderNumber).IsUnique();
            b.HasIndex(x => new { x.VendorStoreId, x.UpdatedAtUtc });
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
            b.Property(x => x.TrackingCode).HasMaxLength(80);
            b.Property(x => x.RefundRequestStatus)
                .HasConversion<string>()
                .HasMaxLength(32)
                .HasDefaultValue(SouqCore.Domain.Enums.RefundRequestStatus.None)
                .IsRequired();
            b.Property(x => x.RefundReason).HasMaxLength(400);
            b.Property(x => x.RefundReviewNote).HasMaxLength(400);
            b.Property(x => x.RefundRequestedAtUtc);
            b.Property(x => x.RefundReviewedAtUtc);
            b.ComplexProperty(x => x.SubtotalAmount, m =>
            {
                m.Property(p => p.Amount).HasColumnName("subtotal_amount").HasPrecision(18, 2);
                m.Property(p => p.Currency).HasColumnName("subtotal_currency").HasMaxLength(3).IsRequired();
            });
            b.ComplexProperty(x => x.PlatformFeeAmount, m =>
            {
                m.Property(p => p.Amount).HasColumnName("platform_fee_amount").HasPrecision(18, 2);
                m.Property(p => p.Currency).HasColumnName("platform_fee_currency").HasMaxLength(3).IsRequired();
            });
            b.ComplexProperty(x => x.VendorNetAmount, m =>
            {
                m.Property(p => p.Amount).HasColumnName("vendor_net_amount").HasPrecision(18, 2);
                m.Property(p => p.Currency).HasColumnName("vendor_net_currency").HasMaxLength(3).IsRequired();
            });
            b.HasMany(x => x.Items)
                .WithOne()
                .HasForeignKey(i => i.VendorOrderId)
                .OnDelete(DeleteBehavior.Cascade);
            b.Navigation(x => x.Items).HasField("_items").UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<OrderItem>(b =>
        {
            b.ToTable("order_items");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.SkuSnapshot).HasMaxLength(32).IsRequired();
            b.Property(x => x.ProductNameEnSnapshot).HasMaxLength(150).IsRequired();
            b.Property(x => x.ProductNameArSnapshot).HasMaxLength(150).IsRequired();
            b.ComplexProperty(x => x.UnitPrice, m =>
            {
                m.Property(p => p.Amount).HasColumnName("unit_price").HasPrecision(18, 2);
                m.Property(p => p.Currency).HasColumnName("unit_currency").HasMaxLength(3).IsRequired();
            });
        });

        modelBuilder.Entity<LedgerEntry>(b =>
        {
            b.ToTable("ledger_entries");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.EntryType).HasConversion<string>().HasMaxLength(32).IsRequired();
            b.Property(x => x.SignedAmount).HasPrecision(18, 2);
            b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            b.Property(x => x.ReferenceId).HasMaxLength(128).IsRequired();
            b.HasIndex(x => new { x.VendorStoreId, x.CreatedAtUtc });
            b.HasIndex(x => x.MasterOrderId);
        });

        modelBuilder.Entity<WebhookEvent>(b =>
        {
            b.ToTable("webhook_events");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Provider).HasMaxLength(32).IsRequired();
            b.Property(x => x.EventId).HasMaxLength(128).IsRequired();
            b.HasIndex(x => new { x.Provider, x.EventId }).IsUnique();
            b.Property(x => x.EventType).HasMaxLength(80).IsRequired();
            b.Property(x => x.PayloadJson).HasColumnType("jsonb");
        });

        modelBuilder.Entity<IdempotencyRecord>(b =>
        {
            b.ToTable("idempotency_records");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Key).HasMaxLength(128).IsRequired();
            b.HasIndex(x => x.Key).IsUnique();
            b.Property(x => x.RequestHash).HasMaxLength(200).IsRequired();
            b.Property(x => x.ResponseBodyJson).HasColumnType("jsonb");
        });

        modelBuilder.Entity<OutboxMessage>(b =>
        {
            b.ToTable("outbox_messages");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.EventType).HasMaxLength(80).IsRequired();
            b.Property(x => x.PayloadJson).HasColumnType("jsonb");
            b.HasIndex(x => new { x.ProcessedAtUtc, x.OccurredAtUtc });
        });

        modelBuilder.Entity<CustomerAddress>(b =>
        {
            b.ToTable("customer_addresses");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.HasIndex(x => x.UserId);
            b.Property(x => x.Label).HasMaxLength(40).IsRequired();
            b.Property(x => x.RecipientName).HasMaxLength(120).IsRequired();
            b.Property(x => x.Phone).HasMaxLength(40);
            b.Property(x => x.City).HasMaxLength(100).IsRequired();
            b.Property(x => x.StreetAddress).HasMaxLength(250).IsRequired();
            b.Property(x => x.PostalCode).HasMaxLength(20);
        });

        modelBuilder.Entity<WishlistItem>(b =>
        {
            b.ToTable("wishlist_items");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.HasIndex(x => new { x.UserId, x.ProductId }).IsUnique();
        });

        modelBuilder.Entity<ProductReview>(b =>
        {
            b.ToTable("product_reviews");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.HasIndex(x => new { x.ProductId, x.CustomerId }).IsUnique();
            b.Property(x => x.AuthorName).HasMaxLength(120).IsRequired();
            b.Property(x => x.Title).HasMaxLength(160).IsRequired();
            b.Property(x => x.Comment).HasMaxLength(1200).IsRequired();
        });

        modelBuilder.Entity<UserNotification>(b =>
        {
            b.ToTable("user_notifications");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.HasIndex(x => new { x.UserId, x.IsRead, x.CreatedAtUtc });
            b.Property(x => x.TitleEn).HasMaxLength(160).IsRequired();
            b.Property(x => x.TitleAr).HasMaxLength(160).IsRequired();
            b.Property(x => x.MessageEn).HasMaxLength(500).IsRequired();
            b.Property(x => x.MessageAr).HasMaxLength(500).IsRequired();
            b.Property(x => x.Category).HasConversion<string>().HasMaxLength(32).IsRequired();
            b.Property(x => x.ActionUrl).HasMaxLength(200);
        });

        modelBuilder.Entity<Coupon>(b =>
        {
            b.ToTable("coupons");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Code).HasMaxLength(40).IsRequired();
            b.HasIndex(x => x.Code).IsUnique();
            b.Property(x => x.DiscountType).HasConversion<string>().HasMaxLength(32).IsRequired();
            b.Property(x => x.DiscountValue).HasPrecision(18, 2);
            b.Property(x => x.MinimumOrderAmount).HasPrecision(18, 2);
        });

        modelBuilder.Entity<PlatformSetting>(b =>
        {
            b.ToTable("platform_settings");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.DefaultCommissionRate).HasPrecision(5, 4);
            b.Property(x => x.UsdToEgpRate).HasPrecision(10, 4);
            b.Property(x => x.SupportEmail).HasMaxLength(160).IsRequired();
            b.Property(x => x.AnnouncementEn).HasMaxLength(400);
            b.Property(x => x.AnnouncementAr).HasMaxLength(400);
        });
    }
}

/// <summary>
/// Design-time factory enabling `dotnet ef migrations` directly against SouqCore.Infrastructure.
/// </summary>
public sealed class SouqCoreDbContextFactory : IDesignTimeDbContextFactory<SouqCoreDbContext>
{
    public SouqCoreDbContext CreateDbContext(string[] args)
    {
        var config = new ConfigurationBuilder()
            .AddEnvironmentVariables()
            .Build();

        var conn = ConnectionStringHelpers.ResolvePostgresConnectionString(config);
        var optionsBuilder = new DbContextOptionsBuilder<SouqCoreDbContext>();
        optionsBuilder.UseNpgsql(conn, npgsql =>
            npgsql.MigrationsAssembly(typeof(SouqCoreDbContext).Assembly.FullName));

        return new SouqCoreDbContext(optionsBuilder.Options);
    }
}

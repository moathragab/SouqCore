using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SouqCore.Application.Abstractions;
using SouqCore.Domain.Entities;
using SouqCore.Domain.Enums;
using SouqCore.Domain.ValueObjects;
using SouqCore.Infrastructure.Persistence;

namespace SouqCore.Infrastructure.Seed;

/// <summary>
/// Idempotent seed data creating Admin, Customers, Approved/Pending Vendors, and 12 studio catalog products.
/// </summary>
public static class SeedData
{
    public static async Task EnsureSeededAsync(IServiceProvider services, CancellationToken ct = default)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SouqCoreDbContext>();
        var config = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();

        if (string.Equals(config["Seed:EnableDemoData"], "false", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var now = clock.UtcNow;

        VendorStore? nordStore;
        VendorStore? kinetikStore;
        VendorStore? atelierStore;

        if (!await db.Users.AnyAsync(ct))
        {
            // 1. Admin + Customers
            var admin = User.Create("admin@souqcore.dev", "Platform Director", hasher.Hash("Admin123!"), UserRole.Admin, now);
            var customer1 = User.Create("customer@souqcore.dev", "Omar Khaled", hasher.Hash("Customer123!"), UserRole.Customer, now);
            var customer2 = User.Create("sara@souqcore.dev", "Sara Al-Mutairi", hasher.Hash("Customer123!"), UserRole.Customer, now);

            await db.Users.AddRangeAsync([admin, customer1, customer2], ct);
            await db.Carts.AddRangeAsync([Cart.Create(customer1.Id, now), Cart.Create(customer2.Id, now)], ct);

            // 2. Vendor Owners + Stores (3 Approved + 1 Pending for Admin review testing)
            var nordOwner = User.Create("vendor.nord@souqcore.dev", "Karim Nabil", hasher.Hash("Vendor123!"), UserRole.Vendor, now);
            var kinetikOwner = User.Create("vendor.kinetik@souqcore.dev", "Hana Tarek", hasher.Hash("Vendor123!"), UserRole.Vendor, now);
            var atelierOwner = User.Create("vendor.atelier@souqcore.dev", "Ziad Mansour", hasher.Hash("Vendor123!"), UserRole.Vendor, now);
            var pendingOwner = User.Create("vendor.pending@souqcore.dev", "Salma Adel", hasher.Hash("Vendor123!"), UserRole.Vendor, now);

            await db.Users.AddRangeAsync([nordOwner, kinetikOwner, atelierOwner, pendingOwner], ct);

            nordStore = VendorStore.Create(
                nordOwner.Id,
                Slug.Of("nord-audio"),
                "Nord Audio",
                "نورد للصوتيات",
                "Precision studio headphones, monitors, and acoustic instruments.",
                "سماعات استوديو وأجهزة صوتية عالية الدقة.",
                now,
                autoApprove: true);

            kinetikStore = VendorStore.Create(
                kinetikOwner.Id,
                Slug.Of("kinetik-lab"),
                "Kinetik Lab",
                "مختبر كينتيك",
                "CNC mechanical keyboards, minimalist optics, and desk hardware.",
                "لوحات مفاتيح ميكانيكية وكاميرات وتجهيزات مكاتب هندسية.",
                now,
                autoApprove: true);

            atelierStore = VendorStore.Create(
                atelierOwner.Id,
                Slug.Of("atelier-solis"),
                "Atelier Solis & Terroir",
                "أتيليه سوليس وتيروار",
                "Architectural desk lighting, pour-over hardware, and specialty coffee.",
                "إضاءة معمارية وأدوات القهوة المختصة والمحاصيل الفاخرة.",
                now,
                autoApprove: true);

            var pendingStore = VendorStore.Create(
                pendingOwner.Id,
                Slug.Of("cairo-leather"),
                "Cairo Leather Craft",
                "حرف القاهرة للجلود",
                "Handcrafted full-grain cognac leather folios and carry goods.",
                "حقائب ومحافظ جلدية طبيعية مصنوعة يدوياً.",
                now,
                autoApprove: false);

            await db.VendorStores.AddRangeAsync([nordStore, kinetikStore, atelierStore, pendingStore], ct);
            await db.SaveChangesAsync(ct);
        }
        else
        {
            var nordSlug = Slug.Of("nord-audio");
            var kinetikSlug = Slug.Of("kinetik-lab");
            var atelierSlug = Slug.Of("atelier-solis");
            nordStore = await db.VendorStores.FirstOrDefaultAsync(s => s.Slug == nordSlug, ct);
            kinetikStore = await db.VendorStores.FirstOrDefaultAsync(s => s.Slug == kinetikSlug, ct);
            atelierStore = await db.VendorStores.FirstOrDefaultAsync(s => s.Slug == atelierSlug, ct);
            if (nordStore is null || kinetikStore is null || atelierStore is null)
            {
                return;
            }
        }

        // 3. Twelve Studio Products + Inventory Items across 5 curated categories
        var seedProducts = new (VendorStore Store, string Sku, string NameEn, string NameAr, string Category, string DescEn, string DescAr, decimal Price, string Image, int Stock, int Threshold)[]
        {
            (nordStore, "AURA-01", "AURA-01 Reference Headphones", "سماعات أورا-01 المرجعية", "Audio",
                "Planar magnetic studio headphones in matte alabaster and anodized espresso aluminum.",
                "سماعات استوديو احترافية بتصميم أبيض مطفي وإطار ألمنيوم متين.",
                240.00m, "/images/products/aura-headphones.jpg", 12, 3),

            (nordStore, "PULSE-02", "PULSE-02 Studio Monitor Pair", "سماعات مكتب بولس-02 (زوج)", "Audio",
                "Matched pair of compact charcoal-black desktop reference monitors.",
                "زوج سماعات مكتبية دقيقة الصوت بتصميم فحمي أنيق.",
                320.00m, "/images/products/pulse-monitors.jpg", 6, 2),

            (nordStore, "DAC-09", "NORD DAC-09 Balanced Amp", "مضخم صوت نورد DAC-09 المتوازن", "Audio",
                "Machined aluminum desktop DAC and Class-A headphone amplifier with knurled brass volume dial.",
                "محول ومضخم صوت مكتبي من الألمنيوم المصقول مع قرص تحكم نحاسي دقيق.",
                195.00m, "/images/products/nord-dac.jpg", 8, 2),

            (kinetikStore, "K65-DECK", "K-65 Aluminum Mechanical Deck", "لوحة مفاتيح K-65 ألمنيوم", "Workspace",
                "65% CNC-machined espresso-black aluminum keyboard with warm ivory PBT keycaps.",
                "لوحة مفاتيح ميكانيكية بهيكل ألمنيوم أسود وأزرار عاجية فاخرة.",
                165.00m, "/images/products/k65-keyboard.jpg", 3, 3),

            (kinetikStore, "FOLIO-05", "FOLIO-05 Architectural Desk Mat", "منظم ومفرش مكتب فوليو-05", "Workspace",
                "Full-grain olive leather and merino wool felt desk pad with machined aluminum pen tray.",
                "مفرش مكتب فاخر من الجلد الطبيعي واللباد الصوفي مع حافظة أقلام ألمنيوم.",
                85.00m, "/images/products/folio-mat.jpg", 15, 4),

            (kinetikStore, "MONO-M", "MONO-M Compact Rangefinder", "كاميرا مونو-إم المدمجة", "Optics",
                "Brushed silver and matte black 35mm compact prime rangefinder camera.",
                "كاميرا مدمجة بعدسة ثابتة 35 مم وهيكل فضي وأسود مطفي.",
                680.00m, "/images/products/mono-camera.jpg", 4, 2),

            (kinetikStore, "PRIME-35", "OPTIC-35 Manual f/1.4 Prime Lens", "عدسة برايم يدوية 35مم f/1.4", "Optics",
                "All-metal manual focus 35mm f/1.4 prime lens with engraved depth-of-field scale.",
                "عدسة تصوير معدنية بفتحة f/1.4 وبؤرة ثابتة 35 مم مع تدريج تركيز محفور.",
                410.00m, "/images/products/prime-lens.jpg", 4, 2),

            (kinetikStore, "PRISM-02", "PRISM-02 Brass Inspection Loupe", "عدسة فحص نحاسية بريزم-02", "Optics",
                "8x achromatic optical glass loupe housed in solid turned brass and matte slate casing.",
                "عدسة تكبير بصرية 8x بهيكل من النحاس المصقول والزجاج النقي.",
                64.00m, "/images/products/film-loupe.jpg", 14, 3),

            (atelierStore, "SOLIS-03", "SOLIS Architectural Desk Lamp", "مصباح مكتب سوليس المعماري", "Lighting",
                "Minimalist Swiss cantilevered steel desk lamp with warm LED diffusion.",
                "مصباح مكتب معماري سويسري بإضاءة دافئة مريحة للعين.",
                155.00m, "/images/products/solis-lamp.jpg", 9, 2),

            (atelierStore, "LUMEN-06", "LUMEN-06 Frosted Globe Sconce", "مصباح لومين-06 الكروي المطفأ", "Lighting",
                "Mouth-blown opal glass sphere resting on a dark forest-green anodized aluminum plinth.",
                "مصباح كرة زجاجية مطفية على قاعدة ألمنيوم بلون أخضر غامق أنيق.",
                130.00m, "/images/products/lumen-globe.jpg", 10, 2),

            (atelierStore, "TERROIR-04", "TERROIR Matte Pour-Over Kettle", "إبريق ترشيح تيروار الأخضر", "Coffee",
                "Deep pine green stainless steel gooseneck kettle with walnut handle.",
                "إبريق ترشيح قهوة ستانلس ستيل بلون أخضر صنوبري ومقبض جوز طبيعي.",
                95.00m, "/images/products/terroir-kettle.jpg", 2, 3),

            (atelierStore, "SINAI-07", "SINAI Single-Origin Reserve (3x)", "مجموعة بن سيناء المختصة (3 عبوات)", "Coffee",
                "Three 250g matte pouches of medium-light single-origin specialty coffee.",
                "ثلاث عبوات قهوة مختصة أحادية المصدر بتحميص متوازن.",
                48.00m, "/images/products/sinai-coffee.jpg", 24, 5)
        };

        var existingSkus = (await db.Products.Select(p => p.Sku).ToListAsync(ct))
            .Select(s => s.Value)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var products = new List<Product>();
        var inventories = new List<InventoryItem>();

        foreach (var item in seedProducts)
        {
            var sku = SkuCode.Of(item.Sku);
            if (existingSkus.Contains(sku.Value))
            {
                continue;
            }

            var product = Product.Create(
                item.Store.Id,
                sku,
                item.NameEn,
                item.NameAr,
                item.Category,
                item.DescEn,
                item.DescAr,
                Money.Of(item.Price, "USD"),
                item.Image,
                now);

            products.Add(product);
            inventories.Add(InventoryItem.Create(product.Id, item.Stock, item.Threshold, now));
        }

        if (products.Count > 0)
        {
            await db.Products.AddRangeAsync(products, ct);
            await db.InventoryItems.AddRangeAsync(inventories, ct);
            await db.SaveChangesAsync(ct);
        }

        // 4. Platform Settings, Promo Coupons, Sample Addresses, Reviews & Initial Notifications (idempotent)
        if (!await db.PlatformSettings.AnyAsync(ct))
        {
            await db.PlatformSettings.AddAsync(PlatformSetting.CreateDefault(now), ct);
        }

        if (!await db.Coupons.AnyAsync(ct))
        {
            await db.Coupons.AddRangeAsync([
                Coupon.Create("WELCOME10", CouponDiscountType.Percentage, 10m, 50m, 500, now.AddYears(1), now),
                Coupon.Create("SOUQ25", CouponDiscountType.FixedUsd, 25m, 150m, 250, now.AddYears(1), now)
            ], ct);
        }

        var customerUser = await db.Users.FirstOrDefaultAsync(u => u.Email == "customer@souqcore.dev", ct);
        var saraUser = await db.Users.FirstOrDefaultAsync(u => u.Email == "sara@souqcore.dev", ct);
        var adminUser = await db.Users.FirstOrDefaultAsync(u => u.Email == "admin@souqcore.dev", ct);
        var nordOwnerUser = await db.Users.FirstOrDefaultAsync(u => u.Email == "vendor.nord@souqcore.dev", ct);

        if (customerUser is not null && !await db.CustomerAddresses.AnyAsync(a => a.UserId == customerUser.Id, ct))
        {
            await db.CustomerAddresses.AddRangeAsync([
                CustomerAddress.Create(customerUser.Id, "Home", customerUser.FullName, "+20 100 555 0142", "Cairo", "15 Gezira St, Zamalek", "11211", true, now),
                CustomerAddress.Create(customerUser.Id, "Office", customerUser.FullName, "+20 100 555 0199", "Cairo", "28 Road 9, Maadi", "11728", false, now)
            ], ct);
        }

        if (customerUser is not null && saraUser is not null && !await db.ProductReviews.AnyAsync(ct))
        {
            var auraSku = SkuCode.Of("AURA-01");
            var k65Sku = SkuCode.Of("K65-DECK");
            var sinaiSku = SkuCode.Of("SINAI-07");
            var solisSku = SkuCode.Of("SOLIS-03");

            var auraProd = await db.Products.FirstOrDefaultAsync(p => p.Sku == auraSku, ct);
            var k65Prod = await db.Products.FirstOrDefaultAsync(p => p.Sku == k65Sku, ct);
            var sinaiProd = await db.Products.FirstOrDefaultAsync(p => p.Sku == sinaiSku, ct);
            var solisProd = await db.Products.FirstOrDefaultAsync(p => p.Sku == solisSku, ct);

            var seedReviews = new List<ProductReview>();
            if (auraProd is not null)
            {
                seedReviews.Add(ProductReview.Create(auraProd.Id, customerUser.Id, customerUser.FullName, 5, "Reference clarity & build", "Crisp imaging across long mixing sessions, and the anodized frame feels rock solid.", true, now.AddDays(-5)));
                seedReviews.Add(ProductReview.Create(auraProd.Id, saraUser.Id, saraUser.FullName, 5, "Balanced warm mids", "Zero listening fatigue even after four hours. Packaging from Nord Audio was impeccable.", true, now.AddDays(-2)));
            }
            if (k65Prod is not null)
            {
                seedReviews.Add(ProductReview.Create(k65Prod.Id, saraUser.Id, saraUser.FullName, 5, "Heavyweight typing feel", "The machined chassis has zero ping and the PBT legends are sharp.", true, now.AddDays(-3)));
            }
            if (sinaiProd is not null)
            {
                seedReviews.Add(ProductReview.Create(sinaiProd.Id, customerUser.Id, customerUser.FullName, 4, "Bright citrus & caramel finish", "Roasted fresh within the same week. Excellent on V60 pour-over.", true, now.AddDays(-1)));
            }
            if (solisProd is not null)
            {
                seedReviews.Add(ProductReview.Create(solisProd.Id, saraUser.Id, saraUser.FullName, 5, "Architectural centerpiece", "Zero flicker warm illumination that transforms the entire studio desk.", true, now.AddDays(-4)));
            }

            if (seedReviews.Count > 0)
            {
                await db.ProductReviews.AddRangeAsync(seedReviews, ct);
            }
        }

        if (!await db.UserNotifications.AnyAsync(ct))
        {
            var initialNotes = new List<UserNotification>();
            if (customerUser is not null)
            {
                initialNotes.Add(UserNotification.Create(
                    customerUser.Id,
                    "Welcome Offer · 10% Off",
                    "عرض ترحيبي · خصم 10%",
                    "Apply promo code WELCOME10 at checkout on orders over $50.",
                    "استخدم كود الخصم WELCOME10 عند الدفع للطلبات فوق $50.",
                    NotificationCategory.Promotion,
                    "/cart",
                    now.AddHours(-2)));
                initialNotes.Add(UserNotification.Create(
                    customerUser.Id,
                    "Saved Addresses Ready",
                    "عناوين التوصيل جاهزة",
                    "Your Home and Office shipping addresses are ready for 1-click checkout.",
                    "عناوين المنزل والعمل محفوظة وجاهزة لإتمام الطلب بنقرة واحدة.",
                    NotificationCategory.Account,
                    "/account",
                    now.AddHours(-4)));
            }
            if (nordOwnerUser is not null)
            {
                initialNotes.Add(UserNotification.Create(
                    nordOwnerUser.Id,
                    "Nord Audio Store Active",
                    "متجر نورد للصوتيات نشط",
                    "Your storefront, inventory tracking, and automated payouts are active.",
                    "متجرك وإدارة المخزون والتحويلات المالية تعمل الآن بكفاءة.",
                    NotificationCategory.Governance,
                    "/vendor",
                    now.AddHours(-3)));
            }
            if (adminUser is not null)
            {
                initialNotes.Add(UserNotification.Create(
                    adminUser.Id,
                    "Studio Pending Review",
                    "متجر بانتظار المراجعة",
                    "Cairo Leather Craft submitted an application and awaits Admin approval.",
                    "تقدّم متجر حرف القاهرة للجلود بطلب اعتماد وينتظر مراجعة الإدارة.",
                    NotificationCategory.Governance,
                    "/admin",
                    now.AddHours(-1)));
            }

            if (initialNotes.Count > 0)
            {
                await db.UserNotifications.AddRangeAsync(initialNotes, ct);
            }
        }

        await db.SaveChangesAsync(ct);

        // 5. Idempotent backfill for pre-existing vendor stores & users migrated from earlier schema
        var storesNeedingDefaults = await db.VendorStores
            .Where(s => s.EstimatedShippingDays < 1)
            .ToListAsync(ct);
        foreach (var store in storesNeedingDefaults)
        {
            store.UpdateSettings(
                store.NameEn,
                store.NameAr,
                store.DescriptionEn,
                store.DescriptionAr,
                store.SupportEmail ?? $"{store.Slug.Value}@souqcore.com",
                store.SupportPhone,
                store.OriginCity ?? "Cairo",
                store.LogoUrl,
                store.ReturnPolicyDays > 0 ? store.ReturnPolicyDays : 14,
                store.EstimatedShippingDays >= 1 ? store.EstimatedShippingDays : 2,
                true);
        }

        var usersNeedingDefaults = await db.Users
            .Where(u => u.PreferredLanguage == "")
            .ToListAsync(ct);
        foreach (var u in usersNeedingDefaults)
        {
            u.UpdateSettings(u.FullName, u.PhoneNumber, "en", true, u.NotifyPromotions);
        }

        if (storesNeedingDefaults.Count > 0 || usersNeedingDefaults.Count > 0)
        {
            await db.SaveChangesAsync(ct);
        }
    }
}

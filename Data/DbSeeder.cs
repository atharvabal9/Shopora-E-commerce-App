using ECommerceApp.Models;
using BCrypt.Net;

namespace ECommerceApp.Data;

public static class DbSeeder
{
    public static async Task SeedAsync(AppDbContext db)
    {
        if (db.Users.Any()) return; // Already seeded

        // ── Users ──────────────────────────────────────────────────────────
        var admin = new User
        {
            FirstName = "Admin",
            LastName = "Arkhe",
            Email = "admin@arkhe.com",
            PasswordHash = BCrypt.HashPassword("Admin@123"),
            Role = "Admin"
        };
        var customer = new User
        {
            FirstName = "Jane",
            LastName = "Doe",
            Email = "jane@example.com",
            PasswordHash = BCrypt.HashPassword("Customer@123"),
            Role = "Customer"
        };
        db.Users.AddRange(admin, customer);

        // ── Categories ─────────────────────────────────────────────────────
        var outerwear = new Category { Name = "Outerwear", Slug = "outerwear", Description = "Jackets, coats, and layers" };
        var tops = new Category { Name = "Tops", Slug = "tops", Description = "Shirts, knitwear, and tees" };
        var footwear = new Category { Name = "Footwear", Slug = "footwear", Description = "Shoes, boots, and sneakers" };
        var accessories = new Category { Name = "Accessories", Slug = "accessories", Description = "Bags, scarves, and more" };
        db.Categories.AddRange(outerwear, tops, footwear, accessories);

        // ── Products ───────────────────────────────────────────────────────
        var products = new List<Product>
        {
            new() { Name = "Oversized Linen Blazer", Slug = "oversized-linen-blazer",
                    Description = "Natural linen blazer with an oversized, relaxed silhouette. Perfect for layering in any season.",
                    Price = 295m, Stock = 42, Brand = "Arkhe Studio", Category = outerwear,
                    Sku = "ARK-OB-001", IsFeatured = true, Tags = "blazer,linen,new" },

            new() { Name = "Wool Overcoat", Slug = "wool-overcoat",
                    Description = "Heavyweight Italian wool blend. Timeless silhouette, impeccable drape.",
                    Price = 485m, Stock = 18, Brand = "Arkhe Studio", Category = outerwear,
                    Sku = "ARK-WC-001", IsFeatured = true, Tags = "coat,wool,premium" },

            new() { Name = "Merino Crew Knit", Slug = "merino-crew-knit",
                    Description = "100% superfine merino wool. Incredibly soft, temperature-regulating, wrinkle-resistant.",
                    Price = 145m, Stock = 85, Brand = "Arkhe Essentials", Category = tops,
                    Sku = "ARK-MK-001", IsFeatured = true, Tags = "knit,merino,essential" },

            new() { Name = "Linen Overshirt", Slug = "linen-overshirt",
                    Description = "Relaxed-fit overshirt in washed linen. Wear open as a layer or buttoned as a shirt.",
                    Price = 195m, Stock = 60, Brand = "Arkhe Studio", Category = tops,
                    Sku = "ARK-LS-001", Tags = "shirt,linen,summer" },

            new() { Name = "Chino Trousers", Slug = "chino-trousers",
                    Description = "Tailored chinos in stretch cotton. Clean lines, modern fit.",
                    Price = 175m, Stock = 72, Brand = "Arkhe Studio", Category = tops,
                    Sku = "ARK-CT-001", Tags = "trousers,chino,classic" },

            new() { Name = "Canvas Sneakers", Slug = "canvas-sneakers",
                    Description = "Hand-stitched organic cotton canvas. Vulcanized rubber sole.",
                    Price = 165m, CompareAtPrice = 220m, Stock = 34, Brand = "Arkhe Footwear", Category = footwear,
                    Sku = "ARK-CS-001", Tags = "sneakers,canvas,sale" },

            new() { Name = "Suede Chelsea Boots", Slug = "suede-chelsea-boots",
                    Description = "Full-grain suede upper with elastic side panels. Leather lining and stacked heel.",
                    Price = 345m, CompareAtPrice = 420m, Stock = 22, Brand = "Arkhe Footwear", Category = footwear,
                    Sku = "ARK-CB-001", IsFeatured = true, Tags = "boots,suede,sale" },

            new() { Name = "Leather Tote", Slug = "leather-tote",
                    Description = "Full-grain vegetable-tanned leather. Spacious interior with laptop sleeve.",
                    Price = 285m, Stock = 15, Brand = "Arkhe Goods", Category = accessories,
                    Sku = "ARK-LT-001", IsFeatured = true, Tags = "bag,leather,work" },

            new() { Name = "Cashmere Scarf", Slug = "cashmere-scarf",
                    Description = "100% Grade-A cashmere. Exceptionally soft, generous 200cm length.",
                    Price = 115m, Stock = 50, Brand = "Arkhe Essentials", Category = accessories,
                    Sku = "ARK-SC-001", Tags = "scarf,cashmere,winter" },

            new() { Name = "Leather Weekender", Slug = "leather-weekender",
                    Description = "Structured full-grain leather duffel. Shoe compartment, trolley strap.",
                    Price = 380m, Stock = 10, Brand = "Arkhe Goods", Category = accessories,
                    Sku = "ARK-LW-001", Tags = "bag,leather,travel" },
        };
        db.Products.AddRange(products);

        // ── Coupons ────────────────────────────────────────────────────────
        db.Coupons.AddRange(
            new Coupon { Code = "WELCOME10", Type = CouponType.Percentage, Value = 10, MinimumOrderAmount = 50, IsActive = true },
            new Coupon { Code = "ARKHE20", Type = CouponType.Fixed, Value = 20, MinimumOrderAmount = 100, IsActive = true },
            new Coupon { Code = "FREESHIP", Type = CouponType.Fixed, Value = 9.99m, IsActive = true }
        );

        await db.SaveChangesAsync();

        // ── Reviews (after products have IDs) ─────────────────────────────
        var blazer = products.First(p => p.Slug == "oversized-linen-blazer");
        db.Reviews.AddRange(
            new Review { Product = blazer, User = customer, Rating = 5, Title = "Absolutely perfect", Body = "The quality is outstanding. Fits beautifully and the linen is so lightweight.", IsVerifiedPurchase = true },
            new Review { Product = products.First(p => p.Slug == "merino-crew-knit"), User = customer, Rating = 5, Title = "Best knitwear I own", Body = "Incredibly soft and doesn't itch at all. Worth every penny.", IsVerifiedPurchase = true }
        );

        await db.SaveChangesAsync();
    }
}

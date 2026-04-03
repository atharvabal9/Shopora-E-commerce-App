using ECommerceApp.Data;
using ECommerceApp.Models;
using Microsoft.EntityFrameworkCore;

namespace ECommerceApp.Services;

// ═══════════════════════════════════════════════════════════════════════════════
// WISHLIST SERVICE
// ═══════════════════════════════════════════════════════════════════════════════

public record WishlistItemDto(
    int Id,
    int ProductId,
    string Name,
    string Slug,
    decimal Price,
    decimal? CompareAtPrice,
    string? ImageUrl,
    string? Brand,
    string CategoryName,
    bool InStock,
    bool IsOnSale,
    double AverageRating,
    string? Note,
    DateTime AddedAt
);

public interface IWishlistService
{
    Task<List<WishlistItemDto>> GetAsync(int userId);
    Task<WishlistItemDto> AddAsync(int userId, int productId, string? note = null);
    Task<bool> RemoveAsync(int userId, int productId);
    Task<bool> IsWishedAsync(int userId, int productId);
    Task MoveToCartAsync(int userId, int productId);
    Task<int> CountAsync(int userId);
}

public class WishlistService : IWishlistService
{
    private readonly AppDbContext _db;
    private readonly ICartService _cart;

    public WishlistService(AppDbContext db, ICartService cart)
    {
        _db = db;
        _cart = cart;
    }

    public async Task<List<WishlistItemDto>> GetAsync(int userId)
    {
        return await _db.WishlistItems
            .Include(w => w.Product).ThenInclude(p => p.Category)
            .Include(w => w.Product).ThenInclude(p => p.Reviews)
            .Where(w => w.UserId == userId)
            .OrderByDescending(w => w.AddedAt)
            .Select(w => MapDto(w))
            .ToListAsync();
    }

    public async Task<WishlistItemDto> AddAsync(int userId, int productId, string? note = null)
    {
        var product = await _db.Products
            .Include(p => p.Category)
            .Include(p => p.Reviews)
            .FirstOrDefaultAsync(p => p.Id == productId && p.IsActive)
            ?? throw new KeyNotFoundException("Product not found.");

        var existing = await _db.WishlistItems
            .FirstOrDefaultAsync(w => w.UserId == userId && w.ProductId == productId);

        if (existing != null)
        {
            existing.Note = note ?? existing.Note;
            await _db.SaveChangesAsync();
            return MapDto(existing, product);
        }

        var item = new WishlistItem
        {
            UserId = userId,
            ProductId = productId,
            Note = note
        };
        _db.WishlistItems.Add(item);
        await _db.SaveChangesAsync();
        return MapDto(item, product);
    }

    public async Task<bool> RemoveAsync(int userId, int productId)
    {
        var item = await _db.WishlistItems
            .FirstOrDefaultAsync(w => w.UserId == userId && w.ProductId == productId);
        if (item == null) return false;
        _db.WishlistItems.Remove(item);
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> IsWishedAsync(int userId, int productId) =>
        await _db.WishlistItems.AnyAsync(w => w.UserId == userId && w.ProductId == productId);

    public async Task MoveToCartAsync(int userId, int productId)
    {
        await _cart.AddItemAsync(userId, null, new DTOs.AddToCartDto(productId, 1));
        await RemoveAsync(userId, productId);
    }

    public async Task<int> CountAsync(int userId) =>
        await _db.WishlistItems.CountAsync(w => w.UserId == userId);

    private static WishlistItemDto MapDto(WishlistItem w, Product? p = null)
    {
        var product = p ?? w.Product;
        return new WishlistItemDto(
            w.Id, product.Id, product.Name, product.Slug,
            product.Price, product.CompareAtPrice, product.ImageUrl,
            product.Brand, product.Category?.Name ?? "",
            product.InStock, product.IsOnSale,
            product.AverageRating, w.Note, w.AddedAt
        );
    }
}

// ═══════════════════════════════════════════════════════════════════════════════
// COMPARISON SERVICE
// ═══════════════════════════════════════════════════════════════════════════════

public record ComparisonProductDto(
    int Id,
    string Name,
    string Slug,
    decimal Price,
    decimal? CompareAtPrice,
    string? ImageUrl,
    string? Brand,
    string CategoryName,
    string Description,
    bool InStock,
    int Stock,
    bool IsOnSale,
    double AverageRating,
    int ReviewCount,
    string? Sku,
    string? Tags,
    DateTime AddedAt
);

public record ComparisonDto(
    int Id,
    List<ComparisonProductDto> Products
);

public interface IComparisonService
{
    Task<ComparisonDto?> GetAsync(int? userId, string? sessionId);
    Task<ComparisonDto> AddAsync(int? userId, string? sessionId, int productId);
    Task<ComparisonDto?> RemoveAsync(int? userId, string? sessionId, int productId);
    Task ClearAsync(int? userId, string? sessionId);
}

public class ComparisonService : IComparisonService
{
    private readonly AppDbContext _db;
    private const int MaxItems = 4;

    public ComparisonService(AppDbContext db) => _db = db;

    private async Task<ComparisonList?> FindListAsync(int? userId, string? sessionId) =>
        await _db.ComparisonLists
            .Include(c => c.Items).ThenInclude(i => i.Product).ThenInclude(p => p.Category)
            .Include(c => c.Items).ThenInclude(i => i.Product).ThenInclude(p => p.Reviews)
            .FirstOrDefaultAsync(c =>
                (userId.HasValue && c.UserId == userId) ||
                (!userId.HasValue && c.SessionId == sessionId));

    public async Task<ComparisonDto?> GetAsync(int? userId, string? sessionId)
    {
        var list = await FindListAsync(userId, sessionId);
        return list == null ? null : MapDto(list);
    }

    public async Task<ComparisonDto> AddAsync(int? userId, string? sessionId, int productId)
    {
        var product = await _db.Products
            .Include(p => p.Category).Include(p => p.Reviews)
            .FirstOrDefaultAsync(p => p.Id == productId && p.IsActive)
            ?? throw new KeyNotFoundException("Product not found.");

        var list = await FindListAsync(userId, sessionId);

        if (list == null)
        {
            list = new ComparisonList { UserId = userId, SessionId = sessionId };
            _db.ComparisonLists.Add(list);
        }

        if (list.Items.Count >= MaxItems)
            throw new InvalidOperationException($"You can compare up to {MaxItems} products at a time.");

        if (list.Items.Any(i => i.ProductId == productId))
            return MapDto(list);

        // Must be same category
        if (list.Items.Any())
        {
            var existingCatId = list.Items.First().Product.CategoryId;
            if (product.CategoryId != existingCatId)
                throw new InvalidOperationException("You can only compare products within the same category.");
        }

        list.Items.Add(new ComparisonItem { ProductId = productId });
        await _db.SaveChangesAsync();

        return MapDto(await FindListAsync(userId, sessionId) ?? list);
    }

    public async Task<ComparisonDto?> RemoveAsync(int? userId, string? sessionId, int productId)
    {
        var list = await FindListAsync(userId, sessionId);
        if (list == null) return null;

        var item = list.Items.FirstOrDefault(i => i.ProductId == productId);
        if (item != null)
        {
            _db.ComparisonItems.Remove(item);
            await _db.SaveChangesAsync();
        }
        return MapDto(await FindListAsync(userId, sessionId) ?? list);
    }

    public async Task ClearAsync(int? userId, string? sessionId)
    {
        var list = await FindListAsync(userId, sessionId);
        if (list == null) return;
        _db.ComparisonItems.RemoveRange(list.Items);
        await _db.SaveChangesAsync();
    }

    private static ComparisonDto MapDto(ComparisonList list) => new(
        list.Id,
        list.Items.OrderBy(i => i.AddedAt).Select(i =>
        {
            var p = i.Product;
            return new ComparisonProductDto(
                p.Id, p.Name, p.Slug, p.Price, p.CompareAtPrice,
                p.ImageUrl, p.Brand, p.Category?.Name ?? "",
                p.Description, p.InStock, p.Stock, p.IsOnSale,
                p.AverageRating, p.ReviewCount, p.Sku, p.Tags,
                i.AddedAt
            );
        }).ToList()
    );
}

// ═══════════════════════════════════════════════════════════════════════════════
// USER PROFILE SERVICE
// ═══════════════════════════════════════════════════════════════════════════════

public record UserProfileFullDto(
    int Id,
    string FirstName,
    string LastName,
    string Email,
    string? Phone,
    string Role,
    DateTime CreatedAt,
    int TotalOrders,
    decimal TotalSpend,
    int WishlistCount,
    List<DTOs.AddressDto> Addresses,
    List<RecentProductDto> RecentlyViewed
);

public record RecentProductDto(
    int Id, string Name, string Slug,
    decimal Price, string? ImageUrl, string? Brand,
    DateTime ViewedAt
);

public interface IUserProfileService
{
    Task<UserProfileFullDto> GetFullProfileAsync(int userId);
    Task<UserProfileFullDto> UpdateProfileAsync(int userId, DTOs.UpdateProfileDto dto);
    Task TrackViewAsync(int userId, int productId);
    Task<List<RecentProductDto>> GetRecentlyViewedAsync(int userId, int count = 8);
    Task ChangePasswordAsync(int userId, string currentPassword, string newPassword);
}

public class UserProfileService : IUserProfileService
{
    private readonly AppDbContext _db;

    public UserProfileService(AppDbContext db) => _db = db;

    public async Task<UserProfileFullDto> GetFullProfileAsync(int userId)
    {
        var user = await _db.Users
            .Include(u => u.Addresses)
            .Include(u => u.Orders)
            .FirstOrDefaultAsync(u => u.Id == userId)
            ?? throw new KeyNotFoundException("User not found.");

        var wishlistCount = await _db.WishlistItems.CountAsync(w => w.UserId == userId);

        var recentlyViewed = await GetRecentlyViewedAsync(userId);

        var paidOrders = user.Orders.Where(o => o.PaymentStatus == PaymentStatus.Paid);

        return new UserProfileFullDto(
            user.Id, user.FirstName, user.LastName,
            user.Email, user.Phone, user.Role, user.CreatedAt,
            user.Orders.Count,
            paidOrders.Sum(o => o.Total),
            wishlistCount,
            user.Addresses.Select(a => new DTOs.AddressDto(
                a.Id, a.FullName, a.Line1, a.Line2,
                a.City, a.State, a.PostalCode, a.Country, a.IsDefault
            )).ToList(),
            recentlyViewed
        );
    }

    public async Task<UserProfileFullDto> UpdateProfileAsync(int userId, DTOs.UpdateProfileDto dto)
    {
        var user = await _db.Users.FindAsync(userId)
            ?? throw new KeyNotFoundException("User not found.");

        if (dto.FirstName != null) user.FirstName = dto.FirstName;
        if (dto.LastName != null) user.LastName = dto.LastName;
        if (dto.Phone != null) user.Phone = dto.Phone;

        await _db.SaveChangesAsync();
        return await GetFullProfileAsync(userId);
    }

    public async Task TrackViewAsync(int userId, int productId)
    {
        var existing = await _db.RecentlyViewed
            .FirstOrDefaultAsync(r => r.UserId == userId && r.ProductId == productId);

        if (existing != null)
        {
            existing.ViewedAt = DateTime.UtcNow;
        }
        else
        {
            // Keep max 20 recently viewed items
            var count = await _db.RecentlyViewed.CountAsync(r => r.UserId == userId);
            if (count >= 20)
            {
                var oldest = await _db.RecentlyViewed
                    .Where(r => r.UserId == userId)
                    .OrderBy(r => r.ViewedAt)
                    .FirstAsync();
                _db.RecentlyViewed.Remove(oldest);
            }
            _db.RecentlyViewed.Add(new RecentlyViewed
            {
                UserId = userId,
                ProductId = productId
            });
        }
        await _db.SaveChangesAsync();
    }

    public async Task<List<RecentProductDto>> GetRecentlyViewedAsync(int userId, int count = 8)
    {
        return await _db.RecentlyViewed
            .Include(r => r.Product)
            .Where(r => r.UserId == userId && r.Product.IsActive)
            .OrderByDescending(r => r.ViewedAt)
            .Take(count)
            .Select(r => new RecentProductDto(
                r.Product.Id, r.Product.Name, r.Product.Slug,
                r.Product.Price, r.Product.ImageUrl,
                r.Product.Brand, r.ViewedAt
            ))
            .ToListAsync();
    }

    public async Task ChangePasswordAsync(int userId, string currentPassword, string newPassword)
    {
        var user = await _db.Users.FindAsync(userId)
            ?? throw new KeyNotFoundException("User not found.");

        if (!BCrypt.Net.BCrypt.Verify(currentPassword, user.PasswordHash))
            throw new UnauthorizedAccessException("Current password is incorrect.");

        if (newPassword.Length < 8)
            throw new ArgumentException("New password must be at least 8 characters.");

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword);
        await _db.SaveChangesAsync();
    }
}

using ECommerceApp.Data;
using ECommerceApp.DTOs;
using ECommerceApp.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using BCrypt.Net;

namespace ECommerceApp.Services;

// ─── Interfaces ───────────────────────────────────────────────────────────────

public interface IAuthService
{
    Task<AuthResponseDto> RegisterAsync(RegisterDto dto);
    Task<AuthResponseDto> LoginAsync(LoginDto dto);
}

public interface IProductService
{
    Task<PagedResult<ProductDto>> GetProductsAsync(ProductQueryDto query);
    Task<ProductDto?> GetBySlugAsync(string slug);
    Task<ProductDto?> GetByIdAsync(int id);
    Task<ProductDto> CreateAsync(CreateProductDto dto);
    Task<ProductDto?> UpdateAsync(int id, UpdateProductDto dto);
    Task<bool> DeleteAsync(int id);
    Task<List<ProductDto>> GetFeaturedAsync(int count = 8);
}

public interface ICategoryService
{
    Task<List<CategoryDto>> GetAllAsync();
    Task<CategoryDto?> GetBySlugAsync(string slug);
    Task<CategoryDto> CreateAsync(CreateCategoryDto dto);
}

public interface ICartService
{
    Task<CartDto?> GetCartAsync(int? userId, string? sessionId);
    Task<CartDto> AddItemAsync(int? userId, string? sessionId, AddToCartDto dto);
    Task<CartDto?> UpdateItemAsync(int? userId, string? sessionId, int itemId, UpdateCartItemDto dto);
    Task<CartDto?> RemoveItemAsync(int? userId, string? sessionId, int itemId);
    Task ClearCartAsync(int? userId, string? sessionId);
}

public interface IOrderService
{
    Task<OrderDto> CreateFromCartAsync(int userId, CreateOrderDto dto);
    Task<PagedResult<OrderDto>> GetUserOrdersAsync(int userId, int page, int pageSize);
    Task<OrderDto?> GetOrderAsync(int id, int? userId = null);
    Task<PagedResult<OrderDto>> GetAllOrdersAsync(int page, int pageSize, string? status = null);
    Task<OrderDto?> UpdateStatusAsync(int id, string status);
}

// ─── Auth Service ─────────────────────────────────────────────────────────────

public class AuthService : IAuthService
{
    private readonly AppDbContext _db;
    private readonly IConfiguration _config;

    public AuthService(AppDbContext db, IConfiguration config)
    {
        _db = db;
        _config = config;
    }

    public async Task<AuthResponseDto> RegisterAsync(RegisterDto dto)
    {
        if (await _db.Users.AnyAsync(u => u.Email == dto.Email))
            throw new InvalidOperationException("Email already registered.");

        var user = new User
        {
            FirstName = dto.FirstName,
            LastName = dto.LastName,
            Email = dto.Email.ToLower(),
            PasswordHash = BCrypt.HashPassword(dto.Password)
        };

        _db.Users.Add(user);
        await _db.SaveChangesAsync();
        return BuildAuthResponse(user);
    }

    public async Task<AuthResponseDto> LoginAsync(LoginDto dto)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == dto.Email.ToLower())
            ?? throw new UnauthorizedAccessException("Invalid email or password.");

        if (!BCrypt.Verify(dto.Password, user.PasswordHash))
            throw new UnauthorizedAccessException("Invalid email or password.");

        if (!user.IsActive)
            throw new UnauthorizedAccessException("Account is disabled.");

        return BuildAuthResponse(user);
    }

    private AuthResponseDto BuildAuthResponse(User user)
    {
        var key = _config["Jwt:Key"] ?? "ARKHE_SECRET_KEY_CHANGE_IN_PRODUCTION_32CHARS!!";
        var issuer = _config["Jwt:Issuer"] ?? "ECommerceApp";
        var audience = _config["Jwt:Audience"] ?? "ECommerceApp";
        var hours = int.Parse(_config["Jwt:ExpiryHours"] ?? "24");
        var expires = DateTime.UtcNow.AddHours(hours);

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Email, user.Email),
            new Claim(ClaimTypes.Name, $"{user.FirstName} {user.LastName}"),
            new Claim(ClaimTypes.Role, user.Role)
        };

        var creds = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
            SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(issuer, audience, claims,
            expires: expires, signingCredentials: creds);

        return new AuthResponseDto(
            new JwtSecurityTokenHandler().WriteToken(token),
            user.Email,
            $"{user.FirstName} {user.LastName}",
            user.Role,
            expires
        );
    }
}

// ─── Product Service ──────────────────────────────────────────────────────────

public class ProductService : IProductService
{
    private readonly AppDbContext _db;

    public ProductService(AppDbContext db) => _db = db;

    public async Task<PagedResult<ProductDto>> GetProductsAsync(ProductQueryDto q)
    {
        var query = _db.Products
            .Include(p => p.Category)
            .Include(p => p.Reviews)
            .Where(p => p.IsActive);

        if (!string.IsNullOrWhiteSpace(q.Search))
            query = query.Where(p => p.Name.Contains(q.Search) ||
                                     p.Description.Contains(q.Search) ||
                                     (p.Brand != null && p.Brand.Contains(q.Search)));

        if (q.CategoryId.HasValue) query = query.Where(p => p.CategoryId == q.CategoryId);
        if (q.MinPrice.HasValue) query = query.Where(p => p.Price >= q.MinPrice);
        if (q.MaxPrice.HasValue) query = query.Where(p => p.Price <= q.MaxPrice);
        if (q.InStock == true) query = query.Where(p => p.Stock > 0);
        if (q.IsOnSale == true) query = query.Where(p => p.CompareAtPrice != null && p.CompareAtPrice > p.Price);
        if (q.IsFeatured == true) query = query.Where(p => p.IsFeatured);

        query = q.SortBy switch
        {
            "price_asc" => query.OrderBy(p => p.Price),
            "price_desc" => query.OrderByDescending(p => p.Price),
            "newest" => query.OrderByDescending(p => p.CreatedAt),
            _ => query.OrderByDescending(p => p.IsFeatured).ThenByDescending(p => p.CreatedAt)
        };

        var total = await query.CountAsync();
        var items = await query
            .Skip((q.Page - 1) * q.PageSize)
            .Take(q.PageSize)
            .ToListAsync();

        return new PagedResult<ProductDto>(
            items.Select(MapToDto).ToList(),
            total, q.Page, q.PageSize,
            (int)Math.Ceiling(total / (double)q.PageSize)
        );
    }

    public async Task<ProductDto?> GetBySlugAsync(string slug)
    {
        var p = await _db.Products
            .Include(p => p.Category)
            .Include(p => p.Reviews).ThenInclude(r => r.User)
            .FirstOrDefaultAsync(p => p.Slug == slug && p.IsActive);
        return p == null ? null : MapToDto(p);
    }

    public async Task<ProductDto?> GetByIdAsync(int id)
    {
        var p = await _db.Products
            .Include(p => p.Category)
            .Include(p => p.Reviews)
            .FirstOrDefaultAsync(p => p.Id == id);
        return p == null ? null : MapToDto(p);
    }

    public async Task<ProductDto> CreateAsync(CreateProductDto dto)
    {
        var slug = GenerateSlug(dto.Name);
        var product = new Product
        {
            Name = dto.Name,
            Slug = slug,
            Description = dto.Description,
            Price = dto.Price,
            CompareAtPrice = dto.CompareAtPrice,
            Stock = dto.Stock,
            Sku = dto.Sku,
            Brand = dto.Brand,
            ImageUrl = dto.ImageUrl,
            Tags = dto.Tags,
            IsFeatured = dto.IsFeatured,
            CategoryId = dto.CategoryId
        };
        _db.Products.Add(product);
        await _db.SaveChangesAsync();
        return await GetByIdAsync(product.Id) ?? throw new Exception("Failed to retrieve created product.");
    }

    public async Task<ProductDto?> UpdateAsync(int id, UpdateProductDto dto)
    {
        var product = await _db.Products.FindAsync(id);
        if (product == null) return null;

        if (dto.Name != null) { product.Name = dto.Name; product.Slug = GenerateSlug(dto.Name); }
        if (dto.Description != null) product.Description = dto.Description;
        if (dto.Price.HasValue) product.Price = dto.Price.Value;
        if (dto.CompareAtPrice.HasValue) product.CompareAtPrice = dto.CompareAtPrice;
        if (dto.Stock.HasValue) product.Stock = dto.Stock.Value;
        if (dto.Brand != null) product.Brand = dto.Brand;
        if (dto.ImageUrl != null) product.ImageUrl = dto.ImageUrl;
        if (dto.Tags != null) product.Tags = dto.Tags;
        if (dto.IsActive.HasValue) product.IsActive = dto.IsActive.Value;
        if (dto.IsFeatured.HasValue) product.IsFeatured = dto.IsFeatured.Value;
        if (dto.CategoryId.HasValue) product.CategoryId = dto.CategoryId.Value;

        await _db.SaveChangesAsync();
        return await GetByIdAsync(id);
    }

    public async Task<bool> DeleteAsync(int id)
    {
        var product = await _db.Products.FindAsync(id);
        if (product == null) return false;
        product.IsActive = false; // Soft delete
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<List<ProductDto>> GetFeaturedAsync(int count = 8)
    {
        var items = await _db.Products
            .Include(p => p.Category)
            .Include(p => p.Reviews)
            .Where(p => p.IsActive && p.IsFeatured)
            .OrderByDescending(p => p.CreatedAt)
            .Take(count)
            .ToListAsync();
        return items.Select(MapToDto).ToList();
    }

    private static ProductDto MapToDto(Product p) => new(
        p.Id, p.Name, p.Slug, p.Description, p.Price, p.CompareAtPrice,
        p.Stock, p.Sku, p.Brand, p.ImageUrl, p.Tags, p.IsActive, p.IsFeatured,
        p.IsOnSale, p.InStock, p.CategoryId, p.Category?.Name ?? "",
        p.AverageRating, p.ReviewCount, p.CreatedAt
    );

    private static string GenerateSlug(string name) =>
        name.ToLower().Replace(" ", "-")
            .Replace("'", "").Replace("\"", "")
            .Replace("&", "and") + "-" + Random.Shared.Next(1000, 9999);
}

// ─── Category Service ─────────────────────────────────────────────────────────

public class CategoryService : ICategoryService
{
    private readonly AppDbContext _db;
    public CategoryService(AppDbContext db) => _db = db;

    public async Task<List<CategoryDto>> GetAllAsync()
    {
        var cats = await _db.Categories.Include(c => c.Products).ToListAsync();
        return cats.Select(c => new CategoryDto(c.Id, c.Name, c.Slug, c.Description,
            c.Products.Count(p => p.IsActive))).ToList();
    }

    public async Task<CategoryDto?> GetBySlugAsync(string slug)
    {
        var c = await _db.Categories.Include(c => c.Products)
            .FirstOrDefaultAsync(c => c.Slug == slug);
        return c == null ? null : new CategoryDto(c.Id, c.Name, c.Slug, c.Description,
            c.Products.Count(p => p.IsActive));
    }

    public async Task<CategoryDto> CreateAsync(CreateCategoryDto dto)
    {
        var cat = new Category
        {
            Name = dto.Name,
            Slug = dto.Name.ToLower().Replace(" ", "-"),
            Description = dto.Description,
            ParentId = dto.ParentId
        };
        _db.Categories.Add(cat);
        await _db.SaveChangesAsync();
        return new CategoryDto(cat.Id, cat.Name, cat.Slug, cat.Description, 0);
    }
}

// ─── Cart Service ─────────────────────────────────────────────────────────────

public class CartService : ICartService
{
    private readonly AppDbContext _db;
    public CartService(AppDbContext db) => _db = db;

    private async Task<Cart?> FindCartAsync(int? userId, string? sessionId)
    {
        return await _db.Carts
            .Include(c => c.Items).ThenInclude(i => i.Product).ThenInclude(p => p.Category)
            .FirstOrDefaultAsync(c =>
                (userId.HasValue && c.UserId == userId) ||
                (!userId.HasValue && c.SessionId == sessionId));
    }

    public async Task<CartDto?> GetCartAsync(int? userId, string? sessionId)
    {
        var cart = await FindCartAsync(userId, sessionId);
        return cart == null ? null : MapToDto(cart);
    }

    public async Task<CartDto> AddItemAsync(int? userId, string? sessionId, AddToCartDto dto)
    {
        var product = await _db.Products.FindAsync(dto.ProductId)
            ?? throw new KeyNotFoundException("Product not found.");

        if (product.Stock < dto.Quantity)
            throw new InvalidOperationException("Insufficient stock.");

        var cart = await FindCartAsync(userId, sessionId);
        if (cart == null)
        {
            cart = new Cart { UserId = userId, SessionId = sessionId };
            _db.Carts.Add(cart);
        }

        var existing = cart.Items.FirstOrDefault(i => i.ProductId == dto.ProductId);
        if (existing != null)
            existing.Quantity += dto.Quantity;
        else
            cart.Items.Add(new CartItem { ProductId = dto.ProductId, Quantity = dto.Quantity });

        cart.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return MapToDto(await FindCartAsync(userId, sessionId) ?? cart);
    }

    public async Task<CartDto?> UpdateItemAsync(int? userId, string? sessionId, int itemId, UpdateCartItemDto dto)
    {
        var cart = await FindCartAsync(userId, sessionId);
        if (cart == null) return null;

        var item = cart.Items.FirstOrDefault(i => i.Id == itemId);
        if (item == null) return MapToDto(cart);

        if (dto.Quantity <= 0)
            cart.Items.Remove(item);
        else
            item.Quantity = dto.Quantity;

        cart.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return MapToDto(await FindCartAsync(userId, sessionId) ?? cart);
    }

    public async Task<CartDto?> RemoveItemAsync(int? userId, string? sessionId, int itemId)
    {
        var cart = await FindCartAsync(userId, sessionId);
        if (cart == null) return null;

        var item = cart.Items.FirstOrDefault(i => i.Id == itemId);
        if (item != null) { cart.Items.Remove(item); await _db.SaveChangesAsync(); }
        return MapToDto(await FindCartAsync(userId, sessionId) ?? cart);
    }

    public async Task ClearCartAsync(int? userId, string? sessionId)
    {
        var cart = await FindCartAsync(userId, sessionId);
        if (cart != null) { _db.CartItems.RemoveRange(cart.Items); await _db.SaveChangesAsync(); }
    }

    private static CartDto MapToDto(Cart c) => new(
        c.Id,
        c.Items.Select(i => new CartItemDto(
            i.Id, i.ProductId, i.Product.Name, i.Product.ImageUrl,
            i.Product.Price, i.Quantity, i.Product.Price * i.Quantity
        )).ToList(),
        c.Subtotal, c.Tax, c.ShippingCost, c.Total, c.ItemCount
    );
}

// ─── Order Service ────────────────────────────────────────────────────────────

public class OrderService : IOrderService
{
    private readonly AppDbContext _db;
    private readonly ICartService _cartService;

    public OrderService(AppDbContext db, ICartService cartService)
    {
        _db = db;
        _cartService = cartService;
    }

    public async Task<OrderDto> CreateFromCartAsync(int userId, CreateOrderDto dto)
    {
        var cart = await _db.Carts
            .Include(c => c.Items).ThenInclude(i => i.Product)
            .FirstOrDefaultAsync(c => c.UserId == userId);

        if (cart == null || !cart.Items.Any())
            throw new InvalidOperationException("Cart is empty.");

        var address = await _db.Addresses.FindAsync(dto.AddressId)
            ?? throw new KeyNotFoundException("Address not found.");

        // Apply coupon
        decimal discount = 0;
        if (!string.IsNullOrEmpty(dto.CouponCode))
        {
            var coupon = await _db.Coupons
                .FirstOrDefaultAsync(c => c.Code == dto.CouponCode && c.IsActive);
            if (coupon != null && (coupon.ExpiresAt == null || coupon.ExpiresAt > DateTime.UtcNow))
            {
                discount = coupon.Type == CouponType.Percentage
                    ? Math.Round(cart.Subtotal * coupon.Value / 100, 2)
                    : coupon.Value;
                coupon.UsageCount++;
            }
        }

        var orderNumber = $"ARK-{DateTime.UtcNow:yyyyMMdd}-{Random.Shared.Next(10000, 99999)}";
        var order = new Order
        {
            OrderNumber = orderNumber,
            UserId = userId,
            Subtotal = cart.Subtotal,
            Tax = cart.Tax,
            ShippingCost = cart.ShippingCost,
            Discount = discount,
            Total = cart.Total - discount,
            ShippingName = address.FullName,
            ShippingLine1 = address.Line1,
            ShippingLine2 = address.Line2,
            ShippingCity = address.City,
            ShippingState = address.State,
            ShippingPostalCode = address.PostalCode,
            ShippingCountry = address.Country,
            Notes = dto.Notes,
            CouponCode = dto.CouponCode,
            Status = OrderStatus.Confirmed,
            PaymentStatus = PaymentStatus.Paid, // Simulate payment success
            Items = cart.Items.Select(i => new OrderItem
            {
                ProductId = i.ProductId,
                ProductName = i.Product.Name,
                UnitPrice = i.Product.Price,
                Quantity = i.Quantity
            }).ToList()
        };

        // Deduct stock
        foreach (var item in cart.Items)
            item.Product.Stock -= item.Quantity;

        _db.Orders.Add(order);
        _db.CartItems.RemoveRange(cart.Items);
        await _db.SaveChangesAsync();

        return MapToDto(order);
    }

    public async Task<PagedResult<OrderDto>> GetUserOrdersAsync(int userId, int page, int pageSize)
    {
        var query = _db.Orders.Include(o => o.Items)
            .Where(o => o.UserId == userId)
            .OrderByDescending(o => o.CreatedAt);

        var total = await query.CountAsync();
        var items = await query.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();

        return new PagedResult<OrderDto>(items.Select(MapToDto).ToList(), total, page, pageSize,
            (int)Math.Ceiling(total / (double)pageSize));
    }

    public async Task<OrderDto?> GetOrderAsync(int id, int? userId = null)
    {
        var query = _db.Orders.Include(o => o.Items).Where(o => o.Id == id);
        if (userId.HasValue) query = query.Where(o => o.UserId == userId);
        var order = await query.FirstOrDefaultAsync();
        return order == null ? null : MapToDto(order);
    }

    public async Task<PagedResult<OrderDto>> GetAllOrdersAsync(int page, int pageSize, string? status = null)
    {
        var query = _db.Orders.Include(o => o.Items).AsQueryable();
        if (!string.IsNullOrEmpty(status) && Enum.TryParse<OrderStatus>(status, true, out var s))
            query = query.Where(o => o.Status == s);
        query = query.OrderByDescending(o => o.CreatedAt);

        var total = await query.CountAsync();
        var items = await query.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        return new PagedResult<OrderDto>(items.Select(MapToDto).ToList(), total, page, pageSize,
            (int)Math.Ceiling(total / (double)pageSize));
    }

    public async Task<OrderDto?> UpdateStatusAsync(int id, string status)
    {
        var order = await _db.Orders.Include(o => o.Items).FirstOrDefaultAsync(o => o.Id == id);
        if (order == null) return null;

        if (Enum.TryParse<OrderStatus>(status, true, out var s))
        {
            order.Status = s;
            order.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();
        }

        return MapToDto(order);
    }

    private static OrderDto MapToDto(Order o) => new(
        o.Id, o.OrderNumber, o.Status.ToString(), o.PaymentStatus.ToString(),
        o.Subtotal, o.Tax, o.ShippingCost, o.Discount, o.Total,
        o.ShippingName, o.ShippingLine1, o.ShippingCity, o.ShippingState, o.ShippingCountry,
        o.TrackingNumber, o.CouponCode,
        o.Items.Select(i => new OrderItemDto(i.Id, i.ProductId, i.ProductName,
            i.UnitPrice, i.Quantity, i.LineTotal)).ToList(),
        o.CreatedAt
    );
}

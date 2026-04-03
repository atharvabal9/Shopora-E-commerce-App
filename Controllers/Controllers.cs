using ECommerceApp.DTOs;
using ECommerceApp.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace ECommerceApp.Controllers;

// ─── Auth Controller ──────────────────────────────────────────────────────────

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly IAuthService _auth;
    public AuthController(IAuthService auth) => _auth = auth;

    /// <summary>Register a new customer account</summary>
    [HttpPost("register")]
    public async Task<IActionResult> Register([FromBody] RegisterDto dto)
    {
        var result = await _auth.RegisterAsync(dto);
        return Ok(result);
    }

    /// <summary>Login and receive a JWT token</summary>
    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginDto dto)
    {
        var result = await _auth.LoginAsync(dto);
        return Ok(result);
    }

    /// <summary>Get current authenticated user info</summary>
    [HttpGet("me")]
    [Authorize]
    public IActionResult Me()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var email = User.FindFirstValue(ClaimTypes.Email);
        var name = User.FindFirstValue(ClaimTypes.Name);
        var role = User.FindFirstValue(ClaimTypes.Role);
        return Ok(new { userId, email, name, role });
    }
}

// ─── Products Controller ──────────────────────────────────────────────────────

[ApiController]
[Route("api/products")]
public class ProductsController : ControllerBase
{
    private readonly IProductService _products;
    public ProductsController(IProductService products) => _products = products;

    /// <summary>List products with filtering, sorting, and pagination</summary>
    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] ProductQueryDto query)
    {
        var result = await _products.GetProductsAsync(query);
        return Ok(result);
    }

    /// <summary>Get featured products for homepage</summary>
    [HttpGet("featured")]
    public async Task<IActionResult> GetFeatured([FromQuery] int count = 8)
    {
        return Ok(await _products.GetFeaturedAsync(count));
    }

    /// <summary>Get product by slug (SEO-friendly URL)</summary>
    [HttpGet("{slug}")]
    public async Task<IActionResult> GetBySlug(string slug)
    {
        var product = await _products.GetBySlugAsync(slug);
        return product == null ? NotFound() : Ok(product);
    }

    /// <summary>Create a new product (Admin only)</summary>
    [HttpPost]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> Create([FromBody] CreateProductDto dto)
    {
        var product = await _products.CreateAsync(dto);
        return CreatedAtAction(nameof(GetBySlug), new { slug = product.Slug }, product);
    }

    /// <summary>Update product (Admin only)</summary>
    [HttpPatch("{id:int}")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateProductDto dto)
    {
        var product = await _products.UpdateAsync(id, dto);
        return product == null ? NotFound() : Ok(product);
    }

    /// <summary>Soft-delete product (Admin only)</summary>
    [HttpDelete("{id:int}")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> Delete(int id)
    {
        var deleted = await _products.DeleteAsync(id);
        return deleted ? NoContent() : NotFound();
    }
}

// ─── Categories Controller ────────────────────────────────────────────────────

[ApiController]
[Route("api/categories")]
public class CategoriesController : ControllerBase
{
    private readonly ICategoryService _categories;
    public CategoriesController(ICategoryService categories) => _categories = categories;

    [HttpGet]
    public async Task<IActionResult> GetAll() => Ok(await _categories.GetAllAsync());

    [HttpGet("{slug}")]
    public async Task<IActionResult> GetBySlug(string slug)
    {
        var cat = await _categories.GetBySlugAsync(slug);
        return cat == null ? NotFound() : Ok(cat);
    }

    [HttpPost]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> Create([FromBody] CreateCategoryDto dto)
    {
        var cat = await _categories.CreateAsync(dto);
        return CreatedAtAction(nameof(GetBySlug), new { slug = cat.Slug }, cat);
    }
}

// ─── Cart Controller ──────────────────────────────────────────────────────────

[ApiController]
[Route("api/cart")]
public class CartController : ControllerBase
{
    private readonly ICartService _cart;
    public CartController(ICartService cart) => _cart = cart;

    private int? UserId => int.TryParse(
        User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
    private string? SessionId => HttpContext.Session.Id;

    [HttpGet]
    public async Task<IActionResult> Get()
    {
        var cart = await _cart.GetCartAsync(UserId, SessionId);
        return Ok(cart ?? new CartDto(0, new(), 0, 0, 0, 0, 0));
    }

    [HttpPost("items")]
    public async Task<IActionResult> AddItem([FromBody] AddToCartDto dto)
    {
        var cart = await _cart.AddItemAsync(UserId, SessionId, dto);
        return Ok(cart);
    }

    [HttpPut("items/{itemId:int}")]
    public async Task<IActionResult> UpdateItem(int itemId, [FromBody] UpdateCartItemDto dto)
    {
        var cart = await _cart.UpdateItemAsync(UserId, SessionId, itemId, dto);
        return cart == null ? NotFound() : Ok(cart);
    }

    [HttpDelete("items/{itemId:int}")]
    public async Task<IActionResult> RemoveItem(int itemId)
    {
        var cart = await _cart.RemoveItemAsync(UserId, SessionId, itemId);
        return cart == null ? NotFound() : Ok(cart);
    }

    [HttpDelete]
    public async Task<IActionResult> Clear()
    {
        await _cart.ClearCartAsync(UserId, SessionId);
        return NoContent();
    }
}

// ─── Orders Controller ────────────────────────────────────────────────────────

[ApiController]
[Route("api/orders")]
[Authorize]
public class OrdersController : ControllerBase
{
    private readonly IOrderService _orders;
    public OrdersController(IOrderService orders) => _orders = orders;

    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private bool IsAdmin => User.IsInRole("Admin");

    [HttpGet]
    public async Task<IActionResult> GetMyOrders([FromQuery] int page = 1, [FromQuery] int pageSize = 10)
    {
        if (IsAdmin)
        {
            var status = Request.Query["status"].ToString();
            return Ok(await _orders.GetAllOrdersAsync(page, pageSize, status));
        }
        return Ok(await _orders.GetUserOrdersAsync(UserId, page, pageSize));
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        var order = await _orders.GetOrderAsync(id, IsAdmin ? null : UserId);
        return order == null ? NotFound() : Ok(order);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateOrderDto dto)
    {
        var order = await _orders.CreateFromCartAsync(UserId, dto);
        return CreatedAtAction(nameof(GetById), new { id = order.Id }, order);
    }

    [HttpPatch("{id:int}/status")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> UpdateStatus(int id, [FromBody] UpdateOrderStatusDto dto)
    {
        var order = await _orders.UpdateStatusAsync(id, dto.Status);
        return order == null ? NotFound() : Ok(order);
    }
}

// ─── Reviews Controller ───────────────────────────────────────────────────────

[ApiController]
[Route("api/reviews")]
public class ReviewsController : ControllerBase
{
    private readonly ECommerceApp.Data.AppDbContext _db;
    public ReviewsController(ECommerceApp.Data.AppDbContext db) => _db = db;

    [HttpGet]
    public async Task<IActionResult> GetByProduct([FromQuery] int productId, [FromQuery] int page = 1, [FromQuery] int pageSize = 10)
    {
        var query = _db.Reviews
            .Where(r => r.ProductId == productId)
            .OrderByDescending(r => r.CreatedAt);

        var total = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.CountAsync(query);
        var items = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions
            .ToListAsync(query.Skip((page - 1) * pageSize).Take(pageSize));

        var dtos = items.Select(r => new ReviewDto(
            r.Id, r.ProductId, $"User #{r.UserId}", r.Rating,
            r.Title, r.Body, r.IsVerifiedPurchase, r.CreatedAt
        )).ToList();

        return Ok(new PagedResult<ReviewDto>(dtos, total, page, pageSize,
            (int)Math.Ceiling(total / (double)pageSize)));
    }

    [HttpPost]
    [Authorize]
    public async Task<IActionResult> Create([FromBody] CreateReviewDto dto)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var exists = await _db.Reviews.AnyAsync(r => r.ProductId == dto.ProductId && r.UserId == userId);
        if (exists) return Conflict("You have already reviewed this product.");

        var review = new ECommerceApp.Models.Review
        {
            ProductId = dto.ProductId,
            UserId = userId,
            Rating = Math.Clamp(dto.Rating, 1, 5),
            Title = dto.Title,
            Body = dto.Body
        };

        _db.Reviews.Add(review);
        await _db.SaveChangesAsync();
        return Ok(review);
    }
}

// ─── Coupons Controller ───────────────────────────────────────────────────────

[ApiController]
[Route("api/coupons")]
public class CouponsController : ControllerBase
{
    private readonly ECommerceApp.Data.AppDbContext _db;
    public CouponsController(ECommerceApp.Data.AppDbContext db) => _db = db;

    [HttpPost("validate")]
    public async Task<IActionResult> Validate([FromBody] ApplyCouponDto dto)
    {
        var coupon = await _db.Coupons.FirstOrDefaultAsync(
            c => c.Code == dto.Code && c.IsActive);

        if (coupon == null)
            return Ok(new CouponResultDto(false, "Coupon not found.", 0));

        if (coupon.ExpiresAt.HasValue && coupon.ExpiresAt < DateTime.UtcNow)
            return Ok(new CouponResultDto(false, "Coupon has expired.", 0));

        if (coupon.UsageLimit.HasValue && coupon.UsageCount >= coupon.UsageLimit)
            return Ok(new CouponResultDto(false, "Coupon usage limit reached.", 0));

        if (coupon.MinimumOrderAmount.HasValue && dto.OrderTotal < coupon.MinimumOrderAmount)
            return Ok(new CouponResultDto(false,
                $"Minimum order amount is ${coupon.MinimumOrderAmount:F2}.", 0));

        var discount = coupon.Type == ECommerceApp.Models.CouponType.Percentage
            ? Math.Round(dto.OrderTotal * coupon.Value / 100, 2)
            : coupon.Value;

        return Ok(new CouponResultDto(true, $"Coupon applied! You save ${discount:F2}.", discount));
    }
}

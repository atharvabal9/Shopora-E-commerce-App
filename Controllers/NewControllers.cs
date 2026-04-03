using ECommerceApp.Data;
using ECommerceApp.DTOs;
using ECommerceApp.Services.Payment;
using ECommerceApp.Services.Storage;
using ECommerceApp.Services.Email;
using ECommerceApp.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace ECommerceApp.Controllers;

// ─── Payment Controller ───────────────────────────────────────────────────────

[ApiController]
[Route("api/payments")]
public class PaymentsController : ControllerBase
{
    private readonly IPaymentService _payment;
    private readonly IConfiguration _config;

    public PaymentsController(IPaymentService payment, IConfiguration config)
    {
        _payment = payment;
        _config = config;
    }

    /// <summary>Get Stripe publishable key for frontend</summary>
    [HttpGet("config")]
    public IActionResult GetConfig() =>
        Ok(new { publishableKey = _payment.GetPublishableKey() });

    /// <summary>Create a PaymentIntent for an order (returns client_secret)</summary>
    [HttpPost("create-intent")]
    [Authorize]
    public async Task<IActionResult> CreatePaymentIntent([FromBody] CreatePaymentIntentRequest request)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var result = await _payment.CreatePaymentIntentAsync(request.OrderId, userId);
        return Ok(result);
    }

    /// <summary>Stripe webhook endpoint — must be public (no auth)</summary>
    [HttpPost("webhook")]
    public async Task<IActionResult> Webhook()
    {
        var payload = await new StreamReader(Request.Body).ReadToEndAsync();
        var signature = Request.Headers["Stripe-Signature"].ToString();

        var result = await _payment.HandleWebhookAsync(payload, signature);
        return result.Success ? Ok() : BadRequest(result.Message);
    }
}

// ─── Upload Controller ────────────────────────────────────────────────────────

[ApiController]
[Route("api/upload")]
[Authorize(Policy = "AdminOnly")]
public class UploadController : ControllerBase
{
    private readonly IStorageService _storage;

    public UploadController(IStorageService storage) => _storage = storage;

    /// <summary>Upload a product image (multipart/form-data)</summary>
    [HttpPost("product/{productId:int}")]
    [RequestSizeLimit(10_000_000)] // 10MB max
    public async Task<IActionResult> UploadProductImage(
        int productId,
        IFormFile file)
    {
        if (file == null || file.Length == 0)
            return BadRequest("No file provided.");

        var result = await _storage.UploadProductImageAsync(file, productId);
        return Ok(result);
    }

    /// <summary>Delete a product image by filename</summary>
    [HttpDelete("{fileName}")]
    public async Task<IActionResult> DeleteImage(string fileName)
    {
        var deleted = await _storage.DeleteImageAsync(fileName);
        return deleted ? NoContent() : NotFound();
    }

    /// <summary>Get all images for a product</summary>
    [HttpGet("product/{productId:int}")]
    [AllowAnonymous]
    public async Task<IActionResult> GetProductImages(int productId)
    {
        var images = await _storage.GetProductImagesAsync(productId);
        return Ok(images);
    }
}

// ─── Search Controller ────────────────────────────────────────────────────────

[ApiController]
[Route("api/search")]
public class SearchController : ControllerBase
{
    private readonly AppDbContext _db;

    public SearchController(AppDbContext db) => _db = db;

    /// <summary>
    /// Full-text search across products with faceted filters.
    /// Supports: q, categoryId, minPrice, maxPrice, brands[], tags[],
    ///           inStock, isOnSale, sortBy, page, pageSize
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Search([FromQuery] SearchQueryDto query)
    {
        var q = _db.Products
            .Include(p => p.Category)
            .Include(p => p.Reviews)
            .Where(p => p.IsActive);

        // ── Full-text search ──────────────────────────────────────────────
        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            var term = query.Q.ToLower().Trim();
            q = q.Where(p =>
                p.Name.ToLower().Contains(term) ||
                p.Description.ToLower().Contains(term) ||
                (p.Brand != null && p.Brand.ToLower().Contains(term)) ||
                (p.Tags != null && p.Tags.ToLower().Contains(term)) ||
                p.Category.Name.ToLower().Contains(term)
            );
        }

        // ── Filters ───────────────────────────────────────────────────────
        if (query.CategoryId.HasValue)
            q = q.Where(p => p.CategoryId == query.CategoryId);

        if (query.MinPrice.HasValue)
            q = q.Where(p => p.Price >= query.MinPrice);

        if (query.MaxPrice.HasValue)
            q = q.Where(p => p.Price <= query.MaxPrice);

        if (query.InStock == true)
            q = q.Where(p => p.Stock > 0);

        if (query.IsOnSale == true)
            q = q.Where(p => p.CompareAtPrice != null && p.CompareAtPrice > p.Price);

        if (query.IsFeatured == true)
            q = q.Where(p => p.IsFeatured);

        if (query.Brands != null && query.Brands.Any())
            q = q.Where(p => p.Brand != null && query.Brands.Contains(p.Brand));

        // ── Sorting ───────────────────────────────────────────────────────
        q = query.SortBy switch
        {
            "price_asc"  => q.OrderBy(p => p.Price),
            "price_desc" => q.OrderByDescending(p => p.Price),
            "newest"     => q.OrderByDescending(p => p.CreatedAt),
            "name_asc"   => q.OrderBy(p => p.Name),
            "name_desc"  => q.OrderByDescending(p => p.Name),
            _            => q.OrderByDescending(p => p.IsFeatured).ThenByDescending(p => p.CreatedAt)
        };

        var totalCount = await q.CountAsync();

        var products = await q
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync();

        // ── Facets (aggregations for filter UI) ───────────────────────────
        var allMatching = await _db.Products
            .Include(p => p.Category)
            .Where(p => p.IsActive &&
                (string.IsNullOrWhiteSpace(query.Q) ||
                 p.Name.ToLower().Contains(query.Q.ToLower()) ||
                 p.Description.ToLower().Contains(query.Q.ToLower())))
            .ToListAsync();

        var facets = new SearchFacets(
            Categories: allMatching
                .GroupBy(p => new { p.CategoryId, p.Category.Name })
                .Select(g => new FacetItem(g.Key.Name, g.Key.CategoryId.ToString(), g.Count()))
                .OrderByDescending(f => f.Count)
                .ToList(),
            Brands: allMatching
                .Where(p => p.Brand != null)
                .GroupBy(p => p.Brand!)
                .Select(g => new FacetItem(g.Key, g.Key, g.Count()))
                .OrderByDescending(f => f.Count)
                .ToList(),
            PriceRange: allMatching.Any()
                ? new PriceRange(allMatching.Min(p => p.Price), allMatching.Max(p => p.Price))
                : new PriceRange(0, 1000)
        );

        return Ok(new SearchResult(
            Items: products.Select(p => new SearchProductDto(
                p.Id, p.Name, p.Slug, p.Price, p.CompareAtPrice,
                p.ImageUrl, p.Brand, p.Category.Name,
                p.IsOnSale, p.InStock, p.IsFeatured,
                p.AverageRating, p.ReviewCount
            )).ToList(),
            TotalCount: totalCount,
            Page: query.Page,
            PageSize: query.PageSize,
            TotalPages: (int)Math.Ceiling(totalCount / (double)query.PageSize),
            Facets: facets
        ));
    }

    /// <summary>Autocomplete suggestions as user types</summary>
    [HttpGet("suggest")]
    public async Task<IActionResult> Suggest([FromQuery] string q, [FromQuery] int limit = 6)
    {
        if (string.IsNullOrWhiteSpace(q) || q.Length < 2)
            return Ok(new List<string>());

        var term = q.ToLower();
        var suggestions = await _db.Products
            .Where(p => p.IsActive &&
                (p.Name.ToLower().Contains(term) ||
                 (p.Brand != null && p.Brand.ToLower().Contains(term)) ||
                 p.Category.Name.ToLower().Contains(term)))
            .OrderByDescending(p => p.IsFeatured)
            .Take(limit)
            .Select(p => new { p.Name, p.Brand, p.Slug, p.Price })
            .ToListAsync();

        return Ok(suggestions);
    }
}

// ─── Admin Controller ─────────────────────────────────────────────────────────

[ApiController]
[Route("api/admin")]
[Authorize(Policy = "AdminOnly")]
public class AdminController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IEmailService _email;

    public AdminController(AppDbContext db, IEmailService email)
    {
        _db = db;
        _email = email;
    }

    /// <summary>Dashboard overview stats</summary>
    [HttpGet("dashboard")]
    public async Task<IActionResult> Dashboard()
    {
        var now = DateTime.UtcNow;
        var startOfMonth = new DateTime(now.Year, now.Month, 1);
        var startOfLastMonth = startOfMonth.AddMonths(-1);

        var totalRevenue = await _db.Orders
            .Where(o => o.PaymentStatus == PaymentStatus.Paid)
            .SumAsync(o => (decimal?)o.Total) ?? 0;

        var monthRevenue = await _db.Orders
            .Where(o => o.PaymentStatus == PaymentStatus.Paid && o.CreatedAt >= startOfMonth)
            .SumAsync(o => (decimal?)o.Total) ?? 0;

        var lastMonthRevenue = await _db.Orders
            .Where(o => o.PaymentStatus == PaymentStatus.Paid &&
                        o.CreatedAt >= startOfLastMonth && o.CreatedAt < startOfMonth)
            .SumAsync(o => (decimal?)o.Total) ?? 0;

        var revenueGrowth = lastMonthRevenue > 0
            ? Math.Round((monthRevenue - lastMonthRevenue) / lastMonthRevenue * 100, 1)
            : 0;

        var totalOrders = await _db.Orders.CountAsync();
        var pendingOrders = await _db.Orders.CountAsync(o => o.Status == OrderStatus.Pending || o.Status == OrderStatus.Confirmed);
        var totalCustomers = await _db.Users.CountAsync(u => u.Role == "Customer");
        var totalProducts = await _db.Products.CountAsync(p => p.IsActive);
        var lowStockProducts = await _db.Products.CountAsync(p => p.IsActive && p.Stock < 10);

        // Recent orders
        var recentOrders = await _db.Orders
            .Include(o => o.User)
            .Include(o => o.Items)
            .OrderByDescending(o => o.CreatedAt)
            .Take(10)
            .Select(o => new
            {
                o.Id,
                o.OrderNumber,
                Customer = $"{o.User.FirstName} {o.User.LastName}",
                o.User.Email,
                o.Total,
                Status = o.Status.ToString(),
                PaymentStatus = o.PaymentStatus.ToString(),
                ItemCount = o.Items.Count,
                o.CreatedAt
            })
            .ToListAsync();

        // Revenue by month (last 6 months)
        var revenueByMonth = await _db.Orders
            .Where(o => o.PaymentStatus == PaymentStatus.Paid && o.CreatedAt >= now.AddMonths(-6))
            .GroupBy(o => new { o.CreatedAt.Year, o.CreatedAt.Month })
            .Select(g => new
            {
                Year = g.Key.Year,
                Month = g.Key.Month,
                Revenue = g.Sum(o => o.Total),
                OrderCount = g.Count()
            })
            .OrderBy(x => x.Year).ThenBy(x => x.Month)
            .ToListAsync();

        // Top products
        var topProducts = await _db.OrderItems
            .Include(oi => oi.Product)
            .GroupBy(oi => new { oi.ProductId, oi.ProductName })
            .Select(g => new
            {
                g.Key.ProductId,
                g.Key.ProductName,
                TotalSold = g.Sum(oi => oi.Quantity),
                Revenue = g.Sum(oi => oi.LineTotal)
            })
            .OrderByDescending(x => x.TotalSold)
            .Take(5)
            .ToListAsync();

        return Ok(new
        {
            Summary = new
            {
                TotalRevenue = totalRevenue,
                MonthRevenue = monthRevenue,
                RevenueGrowth = revenueGrowth,
                TotalOrders = totalOrders,
                PendingOrders = pendingOrders,
                TotalCustomers = totalCustomers,
                TotalProducts = totalProducts,
                LowStockProducts = lowStockProducts
            },
            RecentOrders = recentOrders,
            RevenueByMonth = revenueByMonth,
            TopProducts = topProducts
        });
    }

    /// <summary>List all customers with order stats</summary>
    [HttpGet("customers")]
    public async Task<IActionResult> GetCustomers([FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] string? search = null)
    {
        var q = _db.Users.Include(u => u.Orders).Where(u => u.Role == "Customer");
        if (!string.IsNullOrEmpty(search))
            q = q.Where(u => u.Email.Contains(search) || u.FirstName.Contains(search) || u.LastName.Contains(search));

        var total = await q.CountAsync();
        var customers = await q
            .OrderByDescending(u => u.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(u => new
            {
                u.Id,
                u.FirstName,
                u.LastName,
                u.Email,
                u.Phone,
                u.IsActive,
                u.CreatedAt,
                OrderCount = u.Orders.Count,
                TotalSpend = u.Orders.Where(o => o.PaymentStatus == PaymentStatus.Paid).Sum(o => (decimal?)o.Total) ?? 0,
                LastOrderDate = u.Orders.Any() ? u.Orders.Max(o => (DateTime?)o.CreatedAt) : null
            })
            .ToListAsync();

        return Ok(new { Items = customers, TotalCount = total, Page = page, PageSize = pageSize });
    }

    /// <summary>Toggle customer active status</summary>
    [HttpPatch("customers/{id:int}/status")]
    public async Task<IActionResult> ToggleCustomer(int id)
    {
        var user = await _db.Users.FindAsync(id);
        if (user == null) return NotFound();
        user.IsActive = !user.IsActive;
        await _db.SaveChangesAsync();
        return Ok(new { user.Id, user.IsActive });
    }

    /// <summary>Inventory management — update stock</summary>
    [HttpPatch("inventory/{productId:int}")]
    public async Task<IActionResult> UpdateStock(int productId, [FromBody] UpdateStockDto dto)
    {
        var product = await _db.Products.FindAsync(productId);
        if (product == null) return NotFound();
        product.Stock = dto.Stock;
        await _db.SaveChangesAsync();
        return Ok(new { product.Id, product.Name, product.Stock });
    }

    /// <summary>Get low-stock products (stock &lt; threshold)</summary>
    [HttpGet("inventory/low-stock")]
    public async Task<IActionResult> LowStock([FromQuery] int threshold = 10)
    {
        var products = await _db.Products
            .Include(p => p.Category)
            .Where(p => p.IsActive && p.Stock < threshold)
            .OrderBy(p => p.Stock)
            .Select(p => new { p.Id, p.Name, p.Sku, p.Stock, p.Brand, Category = p.Category.Name })
            .ToListAsync();
        return Ok(products);
    }

    /// <summary>Bulk update order status + optionally send shipping email</summary>
    [HttpPost("orders/bulk-status")]
    public async Task<IActionResult> BulkUpdateOrderStatus([FromBody] BulkOrderStatusDto dto)
    {
        var orders = await _db.Orders
            .Include(o => o.User)
            .Include(o => o.Items).ThenInclude(i => i.Product)
            .Where(o => dto.OrderIds.Contains(o.Id))
            .ToListAsync();

        if (!Enum.TryParse<OrderStatus>(dto.Status, true, out var status))
            return BadRequest("Invalid status value.");

        foreach (var order in orders)
        {
            order.Status = status;
            order.UpdatedAt = DateTime.UtcNow;

            if (status == OrderStatus.Shipped && !string.IsNullOrEmpty(dto.TrackingNumber))
            {
                order.TrackingNumber = dto.TrackingNumber;
                order.ShippingCarrier = dto.Carrier ?? "Standard";
                await _email.SendShippingUpdateAsync(order,
                    dto.TrackingNumber, dto.Carrier ?? "Standard");
            }
        }

        await _db.SaveChangesAsync();
        return Ok(new { Updated = orders.Count });
    }

    /// <summary>Sales analytics - revenue, orders, top items by date range</summary>
    [HttpGet("analytics")]
    public async Task<IActionResult> Analytics([FromQuery] DateTime? from, [FromQuery] DateTime? to)
    {
        var start = from ?? DateTime.UtcNow.AddDays(-30);
        var end = to ?? DateTime.UtcNow;

        var orders = await _db.Orders
            .Include(o => o.Items)
            .Where(o => o.CreatedAt >= start && o.CreatedAt <= end)
            .ToListAsync();

        var paid = orders.Where(o => o.PaymentStatus == PaymentStatus.Paid).ToList();

        return Ok(new
        {
            Period = new { From = start, To = end },
            Revenue = paid.Sum(o => o.Total),
            OrderCount = orders.Count,
            PaidOrderCount = paid.Count,
            AverageOrderValue = paid.Any() ? paid.Average(o => o.Total) : 0,
            ConversionRate = orders.Count > 0 ? Math.Round((double)paid.Count / orders.Count * 100, 1) : 0,
            TopItems = orders.SelectMany(o => o.Items)
                .GroupBy(i => i.ProductName)
                .Select(g => new { Product = g.Key, Qty = g.Sum(i => i.Quantity), Revenue = g.Sum(i => i.LineTotal) })
                .OrderByDescending(x => x.Revenue)
                .Take(10)
                .ToList(),
            DailyRevenue = paid
                .GroupBy(o => o.CreatedAt.Date)
                .Select(g => new { Date = g.Key, Revenue = g.Sum(o => o.Total), Orders = g.Count() })
                .OrderBy(x => x.Date)
                .ToList()
        });
    }
}

// ─── Address Controller ────────────────────────────────────────────────────────

[ApiController]
[Route("api/addresses")]
[Authorize]
public class AddressesController : ControllerBase
{
    private readonly AppDbContext _db;
    public AddressesController(AppDbContext db) => _db = db;

    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var addresses = await _db.Addresses
            .Where(a => a.UserId == UserId)
            .Select(a => new AddressDto(a.Id, a.FullName, a.Line1, a.Line2,
                a.City, a.State, a.PostalCode, a.Country, a.IsDefault))
            .ToListAsync();
        return Ok(addresses);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateAddressDto dto)
    {
        if (dto.IsDefault)
        {
            var existing = await _db.Addresses.Where(a => a.UserId == UserId).ToListAsync();
            existing.ForEach(a => a.IsDefault = false);
        }

        var address = new Address
        {
            UserId = UserId,
            FullName = dto.FullName,
            Line1 = dto.Line1,
            Line2 = dto.Line2,
            City = dto.City,
            State = dto.State,
            PostalCode = dto.PostalCode,
            Country = dto.Country,
            IsDefault = dto.IsDefault
        };
        _db.Addresses.Add(address);
        await _db.SaveChangesAsync();
        return Ok(new AddressDto(address.Id, address.FullName, address.Line1,
            address.Line2, address.City, address.State, address.PostalCode,
            address.Country, address.IsDefault));
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var address = await _db.Addresses.FirstOrDefaultAsync(a => a.Id == id && a.UserId == UserId);
        if (address == null) return NotFound();
        _db.Addresses.Remove(address);
        await _db.SaveChangesAsync();
        return NoContent();
    }
}

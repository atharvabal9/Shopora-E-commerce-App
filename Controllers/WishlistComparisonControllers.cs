using ECommerceApp.DTOs;
using ECommerceApp.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace ECommerceApp.Controllers;

// ─── Wishlist Controller ──────────────────────────────────────────────────────

[ApiController]
[Route("api/wishlist")]
[Authorize]
public class WishlistController : ControllerBase
{
    private readonly IWishlistService _wishlist;
    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    public WishlistController(IWishlistService wishlist) => _wishlist = wishlist;

    /// <summary>Get current user's full wishlist</summary>
    [HttpGet]
    public async Task<IActionResult> Get() =>
        Ok(await _wishlist.GetAsync(UserId));

    /// <summary>Get wishlist item count (for nav badge)</summary>
    [HttpGet("count")]
    public async Task<IActionResult> Count() =>
        Ok(new { count = await _wishlist.CountAsync(UserId) });

    /// <summary>Check if a product is in the wishlist</summary>
    [HttpGet("{productId:int}/check")]
    public async Task<IActionResult> Check(int productId) =>
        Ok(new { wished = await _wishlist.IsWishedAsync(UserId, productId) });

    /// <summary>Add a product to the wishlist</summary>
    [HttpPost("{productId:int}")]
    public async Task<IActionResult> Add(int productId, [FromBody] AddToWishlistDto? dto = null)
    {
        var item = await _wishlist.AddAsync(UserId, productId, dto?.Note);
        return Ok(item);
    }

    /// <summary>Remove a product from the wishlist</summary>
    [HttpDelete("{productId:int}")]
    public async Task<IActionResult> Remove(int productId)
    {
        var removed = await _wishlist.RemoveAsync(UserId, productId);
        return removed ? NoContent() : NotFound();
    }

    /// <summary>Move a wishlist item to cart and remove from wishlist</summary>
    [HttpPost("{productId:int}/move-to-cart")]
    public async Task<IActionResult> MoveToCart(int productId)
    {
        await _wishlist.MoveToCartAsync(UserId, productId);
        return Ok(new { message = "Moved to cart." });
    }
}

// ─── Comparison Controller ────────────────────────────────────────────────────

[ApiController]
[Route("api/compare")]
public class ComparisonController : ControllerBase
{
    private readonly IComparisonService _comparison;
    private int? UserId => int.TryParse(
        User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
    private string? SessionId => HttpContext.Session.Id;

    public ComparisonController(IComparisonService comparison) => _comparison = comparison;

    /// <summary>Get current comparison list</summary>
    [HttpGet]
    public async Task<IActionResult> Get()
    {
        var result = await _comparison.GetAsync(UserId, SessionId);
        return Ok(result ?? new ComparisonDto(0, new()));
    }

    /// <summary>Add a product to compare (max 4, same category)</summary>
    [HttpPost("{productId:int}")]
    public async Task<IActionResult> Add(int productId)
    {
        var result = await _comparison.AddAsync(UserId, SessionId, productId);
        return Ok(result);
    }

    /// <summary>Remove a product from comparison</summary>
    [HttpDelete("{productId:int}")]
    public async Task<IActionResult> Remove(int productId)
    {
        var result = await _comparison.RemoveAsync(UserId, SessionId, productId);
        return Ok(result ?? new ComparisonDto(0, new()));
    }

    /// <summary>Clear the entire comparison list</summary>
    [HttpDelete]
    public async Task<IActionResult> Clear()
    {
        await _comparison.ClearAsync(UserId, SessionId);
        return NoContent();
    }
}

// ─── User Profile Controller ──────────────────────────────────────────────────

[ApiController]
[Route("api/profile")]
[Authorize]
public class ProfileController : ControllerBase
{
    private readonly IUserProfileService _profile;
    private readonly IOrderService _orders;
    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    public ProfileController(IUserProfileService profile, IOrderService orders)
    {
        _profile = profile;
        _orders = orders;
    }

    /// <summary>Get full user profile (stats, addresses, recently viewed)</summary>
    [HttpGet]
    public async Task<IActionResult> GetProfile() =>
        Ok(await _profile.GetFullProfileAsync(UserId));

    /// <summary>Update name / phone</summary>
    [HttpPatch]
    public async Task<IActionResult> UpdateProfile([FromBody] UpdateProfileDto dto) =>
        Ok(await _profile.UpdateProfileAsync(UserId, dto));

    /// <summary>Change password</summary>
    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordDto dto)
    {
        await _profile.ChangePasswordAsync(UserId, dto.CurrentPassword, dto.NewPassword);
        return Ok(new { message = "Password changed successfully." });
    }

    /// <summary>Get user's order history (paginated)</summary>
    [HttpGet("orders")]
    public async Task<IActionResult> GetOrders(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10)
    {
        var result = await _orders.GetUserOrdersAsync(UserId, page, pageSize);
        return Ok(result);
    }

    /// <summary>Get a single order detail (must belong to user)</summary>
    [HttpGet("orders/{id:int}")]
    public async Task<IActionResult> GetOrder(int id)
    {
        var order = await _orders.GetOrderAsync(id, UserId);
        return order == null ? NotFound() : Ok(order);
    }

    /// <summary>Track a product view (for Recently Viewed)</summary>
    [HttpPost("viewed/{productId:int}")]
    public async Task<IActionResult> TrackView(int productId)
    {
        await _profile.TrackViewAsync(UserId, productId);
        return NoContent();
    }

    /// <summary>Get recently viewed products</summary>
    [HttpGet("recently-viewed")]
    public async Task<IActionResult> RecentlyViewed([FromQuery] int count = 8) =>
        Ok(await _profile.GetRecentlyViewedAsync(UserId, count));
}

namespace ECommerceApp.DTOs;

// ─── Auth ─────────────────────────────────────────────────────────────────────

public record RegisterDto(
    string FirstName,
    string LastName,
    string Email,
    string Password
);

public record LoginDto(string Email, string Password);

public record AuthResponseDto(
    string Token,
    string Email,
    string FullName,
    string Role,
    DateTime ExpiresAt
);

// ─── Product ──────────────────────────────────────────────────────────────────

public record ProductDto(
    int Id,
    string Name,
    string Slug,
    string Description,
    decimal Price,
    decimal? CompareAtPrice,
    int Stock,
    string? Sku,
    string? Brand,
    string? ImageUrl,
    string? Tags,
    bool IsActive,
    bool IsFeatured,
    bool IsOnSale,
    bool InStock,
    int CategoryId,
    string CategoryName,
    double AverageRating,
    int ReviewCount,
    DateTime CreatedAt
);

public record CreateProductDto(
    string Name,
    string Description,
    decimal Price,
    decimal? CompareAtPrice,
    int Stock,
    string? Sku,
    string? Brand,
    string? ImageUrl,
    string? Tags,
    bool IsFeatured,
    int CategoryId
);

public record UpdateProductDto(
    string? Name,
    string? Description,
    decimal? Price,
    decimal? CompareAtPrice,
    int? Stock,
    string? Brand,
    string? ImageUrl,
    string? Tags,
    bool? IsActive,
    bool? IsFeatured,
    int? CategoryId
);

public record ProductQueryDto(
    string? Search,
    int? CategoryId,
    decimal? MinPrice,
    decimal? MaxPrice,
    bool? InStock,
    bool? IsOnSale,
    bool? IsFeatured,
    string? SortBy,   // price_asc | price_desc | rating | newest
    int Page = 1,
    int PageSize = 12
);

public record PagedResult<T>(
    List<T> Items,
    int TotalCount,
    int Page,
    int PageSize,
    int TotalPages
);

// ─── Category ─────────────────────────────────────────────────────────────────

public record CategoryDto(int Id, string Name, string Slug, string? Description, int ProductCount);

public record CreateCategoryDto(string Name, string? Description, int? ParentId);

// ─── Cart ─────────────────────────────────────────────────────────────────────

public record CartDto(
    int Id,
    List<CartItemDto> Items,
    decimal Subtotal,
    decimal Tax,
    decimal ShippingCost,
    decimal Total,
    int ItemCount
);

public record CartItemDto(
    int Id,
    int ProductId,
    string ProductName,
    string? ProductImage,
    decimal UnitPrice,
    int Quantity,
    decimal LineTotal
);

public record AddToCartDto(int ProductId, int Quantity = 1);

public record UpdateCartItemDto(int Quantity);

// ─── Order ────────────────────────────────────────────────────────────────────

public record CreateOrderDto(
    int AddressId,
    string? CouponCode,
    string? Notes
);

public record OrderDto(
    int Id,
    string OrderNumber,
    string Status,
    string PaymentStatus,
    decimal Subtotal,
    decimal Tax,
    decimal ShippingCost,
    decimal Discount,
    decimal Total,
    string ShippingName,
    string ShippingLine1,
    string ShippingCity,
    string ShippingState,
    string ShippingCountry,
    string? TrackingNumber,
    string? CouponCode,
    List<OrderItemDto> Items,
    DateTime CreatedAt
);

public record OrderItemDto(
    int Id,
    int ProductId,
    string ProductName,
    decimal UnitPrice,
    int Quantity,
    decimal LineTotal
);

public record UpdateOrderStatusDto(string Status);

// ─── Review ───────────────────────────────────────────────────────────────────

public record CreateReviewDto(
    int ProductId,
    int Rating,
    string? Title,
    string? Body
);

public record ReviewDto(
    int Id,
    int ProductId,
    string ReviewerName,
    int Rating,
    string? Title,
    string? Body,
    bool IsVerifiedPurchase,
    DateTime CreatedAt
);

// ─── User ─────────────────────────────────────────────────────────────────────

public record UserProfileDto(
    int Id,
    string FirstName,
    string LastName,
    string Email,
    string? Phone,
    string Role,
    DateTime CreatedAt
);

public record UpdateProfileDto(
    string? FirstName,
    string? LastName,
    string? Phone
);

// ─── Coupon ───────────────────────────────────────────────────────────────────

public record ApplyCouponDto(string Code, decimal OrderTotal);

public record CouponResultDto(bool IsValid, string Message, decimal Discount);

// ─── Address ──────────────────────────────────────────────────────────────────

public record CreateAddressDto(
    string FullName,
    string Line1,
    string? Line2,
    string City,
    string State,
    string PostalCode,
    string Country,
    bool IsDefault
);

public record AddressDto(
    int Id,
    string FullName,
    string Line1,
    string? Line2,
    string City,
    string State,
    string PostalCode,
    string Country,
    bool IsDefault
);

// ─── Wishlist ─────────────────────────────────────────────────────────────────
public record AddToWishlistDto(string? Note);

// ─── Profile ──────────────────────────────────────────────────────────────────
public record ChangePasswordDto(string CurrentPassword, string NewPassword);

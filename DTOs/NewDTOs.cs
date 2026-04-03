namespace ECommerceApp.DTOs;

// ─── Search DTOs ──────────────────────────────────────────────────────────────

public record SearchQueryDto(
    string? Q,
    int? CategoryId,
    decimal? MinPrice,
    decimal? MaxPrice,
    bool? InStock,
    bool? IsOnSale,
    bool? IsFeatured,
    List<string>? Brands,
    string? SortBy,
    int Page = 1,
    int PageSize = 12
);

public record SearchProductDto(
    int Id,
    string Name,
    string Slug,
    decimal Price,
    decimal? CompareAtPrice,
    string? ImageUrl,
    string? Brand,
    string CategoryName,
    bool IsOnSale,
    bool InStock,
    bool IsFeatured,
    double AverageRating,
    int ReviewCount
);

public record SearchResult(
    List<SearchProductDto> Items,
    int TotalCount,
    int Page,
    int PageSize,
    int TotalPages,
    SearchFacets Facets
);

public record SearchFacets(
    List<FacetItem> Categories,
    List<FacetItem> Brands,
    PriceRange PriceRange
);

public record FacetItem(string Label, string Value, int Count);
public record PriceRange(decimal Min, decimal Max);

// ─── Admin DTOs ───────────────────────────────────────────────────────────────

public record UpdateStockDto(int Stock);

public record BulkOrderStatusDto(
    List<int> OrderIds,
    string Status,
    string? TrackingNumber,
    string? Carrier
);

// ─── Payment DTOs ─────────────────────────────────────────────────────────────

public record CreatePaymentIntentRequest(int OrderId);

using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Processing;
using SixLabors.ImageSharp.Formats.Webp;
using ECommerceApp.Data;
using Microsoft.EntityFrameworkCore;

namespace ECommerceApp.Services.Storage;

// ─── DTOs ─────────────────────────────────────────────────────────────────────

public record UploadResult(
    string OriginalUrl,
    string ThumbnailUrl,
    string FileName,
    long FileSizeBytes,
    int Width,
    int Height
);

// ─── Interface ────────────────────────────────────────────────────────────────

public interface IStorageService
{
    Task<UploadResult> UploadProductImageAsync(IFormFile file, int productId);
    Task<bool> DeleteImageAsync(string fileName);
    Task<List<string>> GetProductImagesAsync(int productId);
}

// ─── Implementation ───────────────────────────────────────────────────────────

public class LocalStorageService : IStorageService
{
    private readonly IConfiguration _config;
    private readonly IWebHostEnvironment _env;
    private readonly AppDbContext _db;
    private readonly ILogger<LocalStorageService> _logger;

    private string UploadPath => Path.Combine(_env.WebRootPath,
        _config["Storage:UploadPath"]?.Replace("wwwroot/", "") ?? "uploads");

    private long MaxSize => long.Parse(_config["Storage:MaxFileSizeBytes"] ?? "5242880");

    private int ThumbWidth => int.Parse(_config["Storage:ThumbnailWidth"] ?? "400");
    private int ThumbHeight => int.Parse(_config["Storage:ThumbnailHeight"] ?? "500");

    private static readonly HashSet<string> AllowedTypes = new()
    {
        "image/jpeg", "image/jpg", "image/png", "image/webp"
    };

    public LocalStorageService(
        IConfiguration config,
        IWebHostEnvironment env,
        AppDbContext db,
        ILogger<LocalStorageService> logger)
    {
        _config = config;
        _env = env;
        _db = db;
        _logger = logger;
        EnsureUploadDirectoriesExist();
    }

    public async Task<UploadResult> UploadProductImageAsync(IFormFile file, int productId)
    {
        // ── Validation ────────────────────────────────────────────────────
        if (file.Length == 0)
            throw new ArgumentException("File is empty.");

        if (file.Length > MaxSize)
            throw new ArgumentException($"File exceeds maximum size of {MaxSize / 1048576}MB.");

        if (!AllowedTypes.Contains(file.ContentType.ToLower()))
            throw new ArgumentException("Invalid file type. Only JPEG, PNG and WebP are allowed.");

        // ── Filenames ─────────────────────────────────────────────────────
        var uniqueId = Guid.NewGuid().ToString("N")[..12];
        var baseFileName = $"product_{productId}_{uniqueId}";
        var originalFileName = $"{baseFileName}.webp";
        var thumbFileName = $"{baseFileName}_thumb.webp";

        var originalPath = Path.Combine(UploadPath, originalFileName);
        var thumbPath = Path.Combine(UploadPath, "thumbs", thumbFileName);

        int origWidth, origHeight;

        // ── Process & Save ────────────────────────────────────────────────
        using (var image = await Image.LoadAsync(file.OpenReadStream()))
        {
            origWidth = image.Width;
            origHeight = image.Height;

            // Auto-rotate based on EXIF
            image.Mutate(x => x.AutoOrient());

            // Save original as WebP (better compression)
            await image.SaveAsWebpAsync(originalPath, new WebpEncoder { Quality = 85 });

            // Generate thumbnail with smart crop
            using var thumb = image.Clone(x =>
            {
                x.Resize(new ResizeOptions
                {
                    Size = new Size(ThumbWidth, ThumbHeight),
                    Mode = ResizeMode.Crop,
                    Position = AnchorPositionMode.Center
                });
            });
            await thumb.SaveAsWebpAsync(thumbPath, new WebpEncoder { Quality = 80 });
        }

        var originalUrl = $"/uploads/{originalFileName}";
        var thumbUrl = $"/uploads/thumbs/{thumbFileName}";
        var fileSize = new FileInfo(originalPath).Length;

        // ── Save to DB ────────────────────────────────────────────────────
        var hasImages = await _db.ProductImages.AnyAsync(pi => pi.ProductId == productId);
        var productImage = new ECommerceApp.Models.ProductImage
        {
            ProductId = productId,
            Url = originalUrl,
            AltText = $"Product {productId} image",
            IsPrimary = !hasImages,   // First image is primary
            SortOrder = await _db.ProductImages.CountAsync(pi => pi.ProductId == productId)
        };

        _db.ProductImages.Add(productImage);

        // Update primary product ImageUrl if first
        if (!hasImages)
        {
            var product = await _db.Products.FindAsync(productId);
            if (product != null) product.ImageUrl = thumbUrl;
        }

        await _db.SaveChangesAsync();

        _logger.LogInformation("Uploaded image {File} for Product {ProductId}", originalFileName, productId);

        return new UploadResult(originalUrl, thumbUrl, originalFileName, fileSize, origWidth, origHeight);
    }

    public async Task<bool> DeleteImageAsync(string fileName)
    {
        var originalPath = Path.Combine(UploadPath, fileName);
        var thumbName = fileName.Replace(".webp", "_thumb.webp");
        var thumbPath = Path.Combine(UploadPath, "thumbs", thumbName);

        var deleted = false;
        if (File.Exists(originalPath)) { File.Delete(originalPath); deleted = true; }
        if (File.Exists(thumbPath)) File.Delete(thumbPath);

        // Remove from DB
        var record = await _db.ProductImages
            .FirstOrDefaultAsync(pi => pi.Url.Contains(fileName));
        if (record != null)
        {
            _db.ProductImages.Remove(record);
            await _db.SaveChangesAsync();
        }

        return deleted;
    }

    public async Task<List<string>> GetProductImagesAsync(int productId)
    {
        return await _db.ProductImages
            .Where(pi => pi.ProductId == productId)
            .OrderBy(pi => pi.SortOrder)
            .Select(pi => pi.Url)
            .ToListAsync();
    }

    private void EnsureUploadDirectoriesExist()
    {
        Directory.CreateDirectory(UploadPath);
        Directory.CreateDirectory(Path.Combine(UploadPath, "thumbs"));
    }
}

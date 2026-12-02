using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Integrations.Images;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EbayManager.Api.Features.Products;

public class ImageProcessingResultDto
{
    public bool UsedAiForMain { get; set; }
    public int ProcessedCount { get; set; }
    public int FailedCount { get; set; }
    public int SkippedCount { get; set; }
    public List<string> Warnings { get; set; } = [];
    public ProductDto Product { get; set; } = new();
}

public class ImageProcessingService
{
    public const string ProcessingPending = "Pending";
    public const string ProcessingFailed = "Failed";
    public const string ProcessingCloudflare = "Cloudflare";
    public const string ProcessingAiMain = "AiMain";

    /// <summary>Ảnh đã được rehost (không còn trỏ về URL nguồn).</summary>
    /// <summary>Đã ở chỗ eBay tải được: Cloudflare, ảnh AI, hoặc mockup AI Studio trên VPS (/media).</summary>
    public static bool IsHosted(ProductImage image) =>
        image.Processing is ProcessingCloudflare or ProcessingAiMain or EbayManager.Api.Features.AiStudio.MockupService.ProcessingMockup;

    /// <summary>Ảnh từ Extension chưa rehost xong — không được đưa lên eBay.</summary>
    public static bool IsUnhosted(ProductImage image) =>
        image.Processing is ProcessingPending or ProcessingFailed;

    private readonly AppDbContext _db;
    private readonly IImageDownloader _downloader;
    private readonly ImageNormalizer _normalizer;
    private readonly IImageHost _host;
    private readonly IMainPhotoAiProcessor _ai;
    private readonly ImageProcessingOptions _options;

    public ImageProcessingService(
        AppDbContext db,
        IImageDownloader downloader,
        ImageNormalizer normalizer,
        IImageHost host,
        IMainPhotoAiProcessor ai,
        IOptions<ImageProcessingOptions> options)
    {
        _db = db;
        _downloader = downloader;
        _normalizer = normalizer;
        _host = host;
        _ai = ai;
        _options = options.Value;
    }

    public async Task<ImageProcessingResultDto> ProcessAsync(User actor, Guid productId, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor); // Kế toán chỉ xem — không ghi đè ảnh / tốn lượt AI (AUDIT 2026-11-04)
        return await ProcessCoreAsync(actor, productId, useAiForMain: true, cancellationToken);
    }

    public async Task<ImageProcessingResultDto> ProcessForImportAsync(Guid productId, CancellationToken cancellationToken)
    {
        return await ProcessCoreAsync(null, productId, useAiForMain: false, cancellationToken);
    }

    private async Task<ImageProcessingResultDto> ProcessCoreAsync(
        User? actor,
        Guid productId,
        bool useAiForMain,
        CancellationToken cancellationToken)
    {
        _ = _options;
        var product = await _db.Products
            .Include(p => p.SourceProduct)
            .Include(p => p.Images)
            .Include(p => p.Aspects)
            .FirstOrDefaultAsync(p => p.Id == productId, cancellationToken);
        if (product is null || (actor is not null && !AccessRules.CanAccessTeam(actor, product.TeamId)))
        {
            throw new AppException(404, "Không tìm thấy sản phẩm.", "not_found");
        }

        var images = product.Images.OrderBy(i => i.SortOrder).ToList();
        if (images.Count == 0)
        {
            throw new AppException(400, "Sản phẩm chưa có ảnh để xử lý.", "validation_error");
        }

        var warnings = new List<string>();
        var usedAi = false;
        var processed = 0;
        var failed = 0;
        var skipped = 0;
        product.ImageProcessingStatus = ProcessingStatus.Processing;
        product.ImageProcessingError = null;
        await _db.SaveChangesAsync(cancellationToken);

        foreach (var image in images)
        {
            // Job chạy lại (Hangfire retry / người dùng bấm Thử lại) chỉ xử lý ảnh còn Pending/Failed.
            // Ảnh đã rehost không tải/upload lại để không tạo bản sao Cloudflare thừa.
            // Mockup AI Studio là ảnh chính người dùng đã chọn — không đem đi làm lại bằng AI.
            var needsAiMain = useAiForMain && image.SortOrder == 0 && image.Processing != ProcessingAiMain
                && image.Processing != EbayManager.Api.Features.AiStudio.MockupService.ProcessingMockup;
            if (IsHosted(image) && !needsAiMain)
            {
                skipped++;
                continue;
            }

            var sourceUrl = string.IsNullOrWhiteSpace(image.OriginalUrl) ? image.Url : image.OriginalUrl;
            image.OriginalUrl = sourceUrl;
            try
            {
                var originalBytes = await _downloader.DownloadAsync(sourceUrl, cancellationToken);
                var cleaned = _normalizer.ToCleanJpeg(originalBytes);
                byte[] toUpload = cleaned;
                var processing = ProcessingCloudflare;

                if (useAiForMain && image.SortOrder == 0)
                {
                    var aiResult = await _ai.ProcessAsync(cleaned, cancellationToken);
                    toUpload = _normalizer.ToCleanJpeg(aiResult.Bytes);
                    usedAi = aiResult.UsedAi;
                    processing = aiResult.UsedAi ? ProcessingAiMain : ProcessingCloudflare;
                    if (!aiResult.UsedAi)
                    {
                        warnings.Add("AI main photo chưa cấu hình hoặc lỗi. Ảnh chính đã làm sạch metadata và rehost Cloudflare.");
                    }
                }

                var fileName = $"{product.Id:N}-{image.SortOrder}.jpg";
                var hosted = await _host.UploadJpegAsync(toUpload, fileName, cancellationToken);
                image.Url = hosted;
                image.Processing = processing;
                processed++;
            }
            catch (AppException ex)
            {
                failed++;
                image.Processing = ProcessingFailed;
                warnings.Add($"Ảnh {image.SortOrder + 1}: {ex.Message}");
            }
            catch (Exception)
            {
                failed++;
                image.Processing = ProcessingFailed;
                warnings.Add($"Ảnh {image.SortOrder + 1}: không xử lý được (kích thước hoặc định dạng không an toàn).");
            }
        }

        if (processed == 0 && skipped == 0)
        {
            product.ImageProcessingStatus = ProcessingStatus.Failed;
            product.ImageProcessingError = Clamp(string.Join(" ", warnings.Take(3)));
            product.UpdatedAt = DateTimeOffset.UtcNow;
            await _db.SaveChangesAsync(cancellationToken);
            throw new AppException(502, "Không xử lý được ảnh nào.", "image_processing_failed",
                new Dictionary<string, string[]> { ["images"] = warnings.ToArray() });
        }

        if (failed > 0)
        {
            // Lỗi một phần không được coi là thành công: ảnh lỗi vẫn trỏ về URL nguồn và
            // không được đưa lên eBay. Sản phẩm ở trạng thái Failed để người dùng thấy và Thử lại.
            product.ImageProcessingStatus = ProcessingStatus.Failed;
            product.ImageProcessingError = Clamp($"{failed}/{images.Count} ảnh chưa rehost được. {string.Join(" ", warnings.Take(3))}");
        }
        else
        {
            product.ImageProcessingStatus = ProcessingStatus.Ready;
            product.ImageProcessingError = null;
        }

        product.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);

        return new ImageProcessingResultDto
        {
            UsedAiForMain = usedAi,
            ProcessedCount = processed,
            FailedCount = failed,
            SkippedCount = skipped,
            Warnings = warnings,
            Product = ToDto(product)
        };
    }

    private static string Clamp(string value) => value.Length <= 500 ? value : value[..500];

    private static ProductDto ToDto(Product product) => new()
    {
        Id = product.Id,
        TeamId = product.TeamId,
        SourceProductId = product.SourceProductId,
        Source = product.SourceProduct?.Source,
        SourceUrl = product.SourceProduct?.SourceUrl,
        SourceFingerprint = product.SourceProduct?.Fingerprint,
        ImportedByUserId = product.SourceProduct?.ImportedByUserId,
        ImportedAt = product.SourceProduct?.CreatedAt,
        Sku = product.Sku,
        Title = product.Title,
        Description = product.Description,
        CostPrice = product.CostPrice,
        SalePrice = product.SalePrice,
        Currency = product.Currency,
        Quantity = product.Quantity,
        Status = product.Status.ToString(),
        HasUserEdits = product.HasUserEdits,
        ImageProcessingStatus = product.ImageProcessingStatus.ToString(),
        AiProcessingStatus = product.AiProcessingStatus.ToString(),
        EnrichmentStatus = ProductEnrichmentState.Status(product),
        ImageProcessingError = product.ImageProcessingError,
        AiProcessingError = product.AiProcessingError,
        CanCreateListing = ProductEnrichmentState.CanCreateListing(product),
        UpdatedAt = product.UpdatedAt,
        Images = product.Images.OrderBy(i => i.SortOrder).Select(i => new ProductImageDto
        {
            Id = i.Id,
            Url = i.Url,
            OriginalUrl = i.OriginalUrl,
            Processing = i.Processing,
            SortOrder = i.SortOrder
        }).ToList(),
        Aspects = product.Aspects.Select(a => new ProductAspectDto { Name = a.Name, Value = a.Value }).ToList()
    };
}

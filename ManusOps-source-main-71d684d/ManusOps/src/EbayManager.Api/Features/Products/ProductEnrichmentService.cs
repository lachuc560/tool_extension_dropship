using System.Text.Json;
using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Common.Text;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Integrations.Ai;
using Hangfire;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Products;

public class ProductEnrichmentService
{
    private readonly AppDbContext _db;
    private readonly ImageProcessingService _images;
    private readonly IAiTextClient _ai;
    private readonly IBackgroundJobClient _jobs;
    private readonly ILogger<ProductEnrichmentService> _logger;

    public ProductEnrichmentService(
        AppDbContext db,
        ImageProcessingService images,
        IAiTextClient ai,
        IBackgroundJobClient jobs,
        ILogger<ProductEnrichmentService> logger)
    {
        _db = db;
        _images = images;
        _ai = ai;
        _jobs = jobs;
        _logger = logger;
    }

    public async Task ProcessAsync(Guid productId, CancellationToken cancellationToken, string target = "both")
    {
        if (target is not ("images" or "ai" or "both")) throw new ArgumentException("Đích xử lý không hợp lệ.", nameof(target));
        Exception? imageFailure = null;
        var initial = await _db.Products.AsNoTracking().FirstOrDefaultAsync(p => p.Id == productId, cancellationToken);
        if (initial is null) return;

        if (target is "images" or "both" && initial.ImageProcessingStatus != ProcessingStatus.Ready)
        {
            try
            {
                var result = await _images.ProcessForImportAsync(productId, cancellationToken);
                if (result.FailedCount > 0)
                {
                    imageFailure = new InvalidOperationException($"{result.FailedCount} image(s) could not be rehosted.");
                    _logger.LogWarning("Image enrichment partially failed for product {ProductId}: {Failed} failed, {Processed} processed",
                        productId, result.FailedCount, result.ProcessedCount);
                }
            }
            catch (Exception ex)
            {
                imageFailure = ex;
                _logger.LogWarning(ex, "Image enrichment failed for product {ProductId}", productId);
            }
        }

        Exception? aiFailure = null;
        var currentStatus = await _db.Products.AsNoTracking().Where(p => p.Id == productId)
            .Select(p => p.AiProcessingStatus).FirstOrDefaultAsync(cancellationToken);
        if (target is "ai" or "both" && currentStatus != ProcessingStatus.Ready)
        {
            try
            {
                await GenerateAiSuggestionAsync(productId, cancellationToken);
            }
            catch (Exception ex)
            {
                aiFailure = ex;
                _logger.LogWarning(ex, "AI enrichment failed for product {ProductId}", productId);
            }
        }

        if (imageFailure is not null || aiFailure is not null)
        {
            throw new InvalidOperationException("Product enrichment is incomplete; Hangfire will retry.", aiFailure ?? imageFailure);
        }
    }

    public async Task RetryAsync(User actor, Guid productId, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var product = await Visible(actor).FirstOrDefaultAsync(p => p.Id == productId, cancellationToken);
        if (product is null) throw new AppException(404, "Không tìm thấy sản phẩm.", "not_found");

        if (product.ImageProcessingStatus == ProcessingStatus.Failed)
        {
            product.ImageProcessingStatus = ProcessingStatus.Pending;
            product.ImageProcessingError = null;
        }
        if (product.AiProcessingStatus == ProcessingStatus.Failed)
        {
            product.AiProcessingStatus = ProcessingStatus.Pending;
            product.AiProcessingError = null;
        }
        product.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
        _jobs.Enqueue<ProductEnrichmentJob>(job => job.Execute(product.Id));
    }

    public async Task ApplyAiAsync(User actor, Guid productId, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var product = await Visible(actor).Include(p => p.Aspects).FirstOrDefaultAsync(p => p.Id == productId, cancellationToken);
        if (product is null) throw new AppException(404, "Không tìm thấy sản phẩm.", "not_found");
        if (product.AiProcessingStatus != ProcessingStatus.Ready)
        {
            throw new AppException(409, "Đề xuất AI chưa sẵn sàng.", "ai_not_ready");
        }

        if (!string.IsNullOrWhiteSpace(product.AiSuggestedTitle)) product.Title = product.AiSuggestedTitle;
        if (!string.IsNullOrWhiteSpace(product.AiSuggestedDescription)) product.Description = product.AiSuggestedDescription;
        var nextSortOrder = product.Aspects.Select(a => a.SortOrder).DefaultIfEmpty(-1).Max() + 1;
        foreach (var pair in ParseDictionary(product.AiSuggestedAspectsJson))
        {
            var existing = product.Aspects.FirstOrDefault(a => a.Name.Equals(pair.Key, StringComparison.OrdinalIgnoreCase));
            if (existing is null)
            {
                // Chỉ đánh dấu AI khi người dùng áp dụng, không phải khi AI mới đề xuất.
                _db.ProductAspects.Add(new ProductAspect
                {
                    Id = Guid.NewGuid(), ProductId = product.Id, Name = pair.Key, Value = pair.Value,
                    Source = "ai", SortOrder = nextSortOrder++
                });
            }
            else if (string.IsNullOrWhiteSpace(existing.Value))
            {
                existing.Value = pair.Value;
                existing.Source = "ai";
            }
        }

        var now = DateTimeOffset.UtcNow;
        product.AiAppliedAt = now;
        product.ContentReviewedAt = now;
        product.HasUserEdits = true;
        product.UpdatedAt = now;
        _db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = actor.Id,
            Action = "product.ai_apply",
            EntityType = nameof(Product),
            EntityId = product.Id.ToString(),
            CreatedAt = now
        });
        await _db.SaveChangesAsync(cancellationToken);
    }

    private async Task GenerateAiSuggestionAsync(Guid productId, CancellationToken cancellationToken)
    {
        var product = await _db.Products.Include(p => p.Aspects).FirstOrDefaultAsync(p => p.Id == productId, cancellationToken);
        if (product is null) return;
        product.AiProcessingStatus = ProcessingStatus.Processing;
        product.AiProcessingError = null;
        await _db.SaveChangesAsync(cancellationToken);

        try
        {
            var context = new AiProductContext
            {
                Title = product.Title,
                Description = product.Description,
                AspectHints = product.Aspects.Select(a => $"{a.Name}={a.Value}").ToList()
            };
            var seo = await _ai.SuggestSeoAsync(context, cancellationToken);
            var title = MarketplaceTextGuard.Sanitize(seo.Title);
            if (title.Length > 80) title = title[..80].Trim();
            var description = MarketplaceTextGuard.Sanitize(seo.Description);
            var warnings = seo.Warnings.Concat(MarketplaceTextGuard.Violations(description)).Distinct().ToList();
            var suggestedAspects = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (product.Channel == CatalogChannel.Dropship)
            {
                var aspects = await _ai.SuggestAspectsAsync(context, cancellationToken);
                foreach (var pair in aspects.Suggestions)
                {
                    var name = pair.Key.Trim();
                    var value = pair.Value.Trim();
                    if (name.Length is > 0 and <= 100 && value.Length is > 0 and <= 400)
                    {
                        suggestedAspects[name] = value;
                    }
                }
                warnings.AddRange(aspects.Warnings);
            }

            product.AiSuggestedTitle = string.IsNullOrWhiteSpace(title) ? product.Title : title;
            product.AiSuggestedDescription = string.IsNullOrWhiteSpace(description) ? product.Description : description;
            product.AiSuggestedAspectsJson = JsonSerializer.Serialize(suggestedAspects);
            product.AiWarningsJson = JsonSerializer.Serialize(warnings.Distinct().ToList());
            product.AiSuggestionSource = seo.Source;
            product.AiSuggestedAt = DateTimeOffset.UtcNow;
            product.AiProcessingStatus = ProcessingStatus.Ready;
            product.AiProcessingError = null;
            product.UpdatedAt = DateTimeOffset.UtcNow;
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            product.AiProcessingStatus = ProcessingStatus.Failed;
            product.AiProcessingError = "Không tạo được đề xuất AI. Bấm Thử lại.";
            product.UpdatedAt = DateTimeOffset.UtcNow;
            await _db.SaveChangesAsync(cancellationToken);
            throw new InvalidOperationException("AI suggestion failed.", ex);
        }
    }

    private IQueryable<Product> Visible(User actor)
    {
        var query = _db.Products.AsQueryable();
        if (actor.Role == UserRole.SystemAdmin) return query;
        return actor.TeamId is null ? query.Where(_ => false) : query.Where(p => p.TeamId == actor.TeamId);
    }

    internal static Dictionary<string, string> ParseDictionary(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(json)
                ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
        catch (JsonException)
        {
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
    }
}

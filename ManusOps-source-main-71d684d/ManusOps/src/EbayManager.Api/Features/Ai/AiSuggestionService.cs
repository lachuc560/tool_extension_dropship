using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Common.Text;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Products;
using EbayManager.Api.Features.Products.Aspects;
using EbayManager.Api.Integrations.Ai;
using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;

namespace EbayManager.Api.Features.Ai;

public class DescriptionSuggestionDto
{
    public string Description { get; set; } = string.Empty;
    public List<string> Warnings { get; set; } = [];
    public string Source { get; set; } = "heuristic";
    public string Label { get; set; } = "Đề xuất AI — chưa lưu";
}

public class AspectSuggestionRequest
{
    public string? MarketplaceId { get; set; }
    public string CategoryId { get; set; } = string.Empty;
}

public class SeoSuggestionDto
{
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public List<string> Warnings { get; set; } = [];
    public string Source { get; set; } = "heuristic";
    public string Label { get; set; } = "Đề xuất SEO — chưa lưu";
}

public class AspectSuggestionDto
{
    public Dictionary<string, string> Suggestions { get; set; } = [];
    public List<string> MissingRequiredAspects { get; set; } = [];
    public List<string> Warnings { get; set; } = [];
    public string CategoryId { get; set; } = string.Empty;
    public string MarketplaceId { get; set; } = "EBAY_US";
    public string Source { get; set; } = "heuristic";
    public string Label { get; set; } = "Đề xuất AI — chưa lưu";
}

public class AiSuggestionService
{
    private readonly AppDbContext _db;
    private readonly IAiTextClient _ai;
    private readonly ProductAspectMappingService _mapping;

    public AiSuggestionService(AppDbContext db, IAiTextClient ai, ProductAspectMappingService mapping)
    {
        _db = db;
        _ai = ai;
        _mapping = mapping;
    }

    public async Task<DescriptionSuggestionDto> SuggestDescriptionAsync(User actor, Guid productId, CancellationToken cancellationToken)
    {
        var product = await LoadVisibleAsync(actor, productId, cancellationToken);
        var suggestion = await _ai.SuggestDescriptionAsync(ToContext(product, [], []), cancellationToken);
        var description = MarketplaceTextGuard.Sanitize(suggestion.Description);
        var warnings = suggestion.Warnings.Concat(MarketplaceTextGuard.Violations(description)).Distinct().ToList();
        return new DescriptionSuggestionDto
        {
            Description = description,
            Warnings = warnings,
            Source = suggestion.Source
        };
    }

    public async Task<AspectSuggestionDto> SuggestAspectsAsync(
        User actor,
        Guid productId,
        AspectSuggestionRequest request,
        CancellationToken cancellationToken)
    {
        var product = await LoadVisibleAsync(actor, productId, cancellationToken);
        var marketplaceId = string.IsNullOrWhiteSpace(request.MarketplaceId) ? product.MarketplaceId : request.MarketplaceId.Trim().ToUpperInvariant();
        var categoryId = string.IsNullOrWhiteSpace(request.CategoryId) ? product.CategoryId ?? string.Empty : request.CategoryId.Trim();
        if (string.IsNullOrWhiteSpace(categoryId))
        {
            throw new AppException(400, "Cần category eBay để đề xuất item specifics.", "validation_error",
                new Dictionary<string, string[]> { ["categoryId"] = ["Chọn category."] });
        }

        var mapping = await _mapping.MapAsync(actor, productId,
            new MapProductAspectsRequest { MarketplaceId = marketplaceId, CategoryId = categoryId }, cancellationToken);
        var aspects = mapping.Aspects;
        var warnings = mapping.Warnings.ToList();
        if (aspects.Count == 0)
        {
            // Không có schema thật thì không gọi AI với danh sách mặc định tự đặt.
            return new AspectSuggestionDto
            {
                CategoryId = categoryId, MarketplaceId = marketplaceId, Warnings = warnings, Source = "unavailable"
            };
        }

        var filled = mapping.Mapped.Select(x => AspectNameNormalizer.Normalize(x.AspectName)).ToHashSet();
        var empty = aspects.Where(a => !filled.Contains(AspectNameNormalizer.Normalize(a.Name))).ToList();
        var required = empty.Where(AspectMapper.IsRequired).Select(a => a.Name).ToList();
        var recommended = empty.Where(a => !AspectMapper.IsRequired(a) && AspectMapper.IsRecommended(a)).Select(a => a.Name).ToList();
        if (required.Count + recommended.Count == 0)
            return new AspectSuggestionDto { CategoryId = categoryId, MarketplaceId = marketplaceId, Warnings = warnings, Source = "ai" };

        var context = ToContext(product, required, recommended);
        context.AspectHints = mapping.Mapped.Select(x => $"{x.AspectName}={x.Value}").Concat(context.AspectHints).Distinct().ToList();
        var suggestion = await _ai.SuggestAspectsAsync(context, cancellationToken);
        warnings.AddRange(suggestion.Warnings);

        // Provider có thể trả dư tên; chỉ nhận các ô trống đã hỏi, không để AI thay ô user hoặc kết quả map.
        var requested = required.Concat(recommended).Select(AspectNameNormalizer.Normalize).ToHashSet();
        var candidates = suggestion.Suggestions.Where(x => requested.Contains(AspectNameNormalizer.Normalize(x.Key)))
            .Select(x => new AspectInput(x.Key, x.Value)).ToList();
        var validated = AspectMapper.Map("", candidates, empty, []);
        warnings.AddRange(validated.Warnings);
        warnings.AddRange(validated.Unmapped.Select(x => $"{x.Name}: {x.Reason}"));
        var accepted = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var evidence = new[] { context.Title, context.Description ?? "" }.Concat(context.AspectHints).ToList();
        var explicitIdentifiers = IdentifierExtractor.Extract(context.AspectHints.Select(h => h.Split('=', 2))
            .Where(p => p.Length == 2).Select(p => new AspectInput(p[0], p[1])), null, context.Title, context.Description);
        foreach (var candidate in validated.Mapped)
        {
            // Không nhận giá trị AI không tìm thấy trong bằng chứng đầu vào; thà để trống cho người duyệt.
            var isIdentifier = AspectNameNormalizer.Normalize(candidate.AspectName) is "isbn" or "upc" or "ean" or "mpn" or "brand";
            var supported = isIdentifier
                ? explicitIdentifiers.Any(x => x.Name.Equals(candidate.AspectName, StringComparison.OrdinalIgnoreCase)
                    && x.Value.Equals(candidate.Value, StringComparison.OrdinalIgnoreCase))
                : evidence.Any(text => Regex.IsMatch(AspectValueCleaner.CollapseWhitespace(text),
                    @"(?<![\p{L}\p{N}])" + Regex.Escape(candidate.Value) + @"(?![\p{L}\p{N}])", RegexOptions.IgnoreCase));
            // Từ khóa trong tựa sách không xác định được tác giả/nhà xuất bản; cần nhãn nguồn nói rõ quan hệ.
            if (AspectNameNormalizer.Normalize(candidate.AspectName) is "author" or "publisher")
                supported = evidence.Any(text => Regex.IsMatch(text,
                    @"\b" + Regex.Escape(candidate.AspectName) + @"\s*[:=]\s*" + Regex.Escape(candidate.Value)
                    + @"\s*(?:[.;|\r\n<]|$)", RegexOptions.IgnoreCase));
            if (!supported)
            {
                warnings.Add($"{candidate.AspectName}: chưa có bằng chứng trong nguồn cho giá trị AI đề xuất.");
                continue;
            }
            if (accepted.TryGetValue(candidate.AspectName, out var previous))
                accepted[candidate.AspectName] = $"{previous}, {candidate.Value}";
            else accepted[candidate.AspectName] = candidate.Value;
        }

        var missing = required
            .Where(name => !accepted.TryGetValue(name, out var value) || string.IsNullOrWhiteSpace(value))
            .ToList();
        if (missing.Count > 0)
        {
            warnings.Add("Còn thiếu thuộc tính bắt buộc. Hãy điền tay trước khi đăng.");
        }

        return new AspectSuggestionDto
        {
            Suggestions = accepted,
            MissingRequiredAspects = missing,
            Warnings = warnings.Distinct().ToList(),
            CategoryId = categoryId,
            MarketplaceId = marketplaceId,
            Source = "ai"
        };
    }

    public async Task<SeoSuggestionDto> SuggestSeoAsync(User actor, Guid productId, CancellationToken cancellationToken)
    {
        var product = await LoadVisibleAsync(actor, productId, cancellationToken);
        if (product.Channel != CatalogChannel.Dropship)
        {
            throw new AppException(400, "AI SEO title/description chỉ dùng cho Dropship. POD dùng template listing.", "wrong_channel");
        }

        var suggestion = await _ai.SuggestSeoAsync(ToContext(product, [], []), cancellationToken);
        var title = MarketplaceTextGuard.Sanitize(suggestion.Title);
        if (title.Length > 80) title = title[..80].Trim();
        var description = MarketplaceTextGuard.Sanitize(suggestion.Description);
        var warnings = suggestion.Warnings.Concat(MarketplaceTextGuard.Violations(description)).Distinct().ToList();
        return new SeoSuggestionDto
        {
            Title = title,
            Description = description,
            Warnings = warnings,
            Source = suggestion.Source
        };
    }

    private async Task<Product> LoadVisibleAsync(User actor, Guid productId, CancellationToken cancellationToken)
    {
        var query = _db.Products.AsNoTracking().Include(p => p.Aspects).Include(p => p.Images).AsQueryable();
        if (actor.Role != UserRole.SystemAdmin)
        {
            query = actor.TeamId is null ? query.Where(_ => false) : query.Where(p => p.TeamId == actor.TeamId);
        }

        var product = await query.FirstOrDefaultAsync(p => p.Id == productId, cancellationToken);
        if (product is null)
        {
            throw new AppException(404, "Không tìm thấy sản phẩm.", "not_found");
        }

        return product;
    }

    private static AiProductContext ToContext(Product product, IReadOnlyList<string> required, IReadOnlyList<string> recommended) => new()
    {
        Title = product.Title,
        Description = product.Description,
        AspectHints = product.Aspects.Select(a => $"{a.Name}={a.Value}").ToList(),
        RequiredAspects = required,
        RecommendedAspects = recommended
    };

}

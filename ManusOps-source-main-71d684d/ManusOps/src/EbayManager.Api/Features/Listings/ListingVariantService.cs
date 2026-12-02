using EbayManager.Api.Common.Errors;
using EbayManager.Api.Common.Text;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Integrations.Ai;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Listings;

public class ListingVariantService(AppDbContext db, IAiTextClient ai)
{
    public Task<AiVariantSuggestion> GenerateAsync(Listing listing, CancellationToken ct) => GenerateAsync(listing, null, ct);

    public async Task<AiVariantSuggestion> GenerateAsync(Listing listing, int? seed, CancellationToken ct)
    {
        var product = await db.Products.Include(p => p.Aspects).FirstAsync(p => p.Id == listing.ProductId && p.TeamId == listing.TeamId, ct);
        var account = await db.EbayAccounts.FirstAsync(a => a.Id == listing.EbayAccountId && a.TeamId == listing.TeamId, ct);
        var others = await db.Listings.AsNoTracking().Where(l => l.ProductId == listing.ProductId && l.TeamId == listing.TeamId && l.Id != listing.Id && l.Status != ListingStatus.Ended)
            .Select(l => l.Title ?? l.Product.Title).ToListAsync(ct);
        // Các nháp chưa SaveChanges cũng tham gia để caller F2 không phải lưu từng biến thể.
        others.AddRange(db.Listings.Local.Where(l => l.ProductId == listing.ProductId && l.TeamId == listing.TeamId && l.Id != listing.Id && l.Status != ListingStatus.Ended)
            .Select(l => l.Title ?? product.Title));
        var used = new[] { product.Title }.Concat(others).Distinct().ToArray();
        var actualSeed = seed ?? unchecked(listing.VariantSeed + 1);
        var suggestion = await ai.SuggestListingVariantAsync(new AiVariantContext
        {
            Title = product.Title, Description = product.Description,
            AspectHints = product.Aspects.Where(a => !string.IsNullOrWhiteSpace(a.Value)).Select(a => $"{a.Name}={a.Value}").ToArray(),
            UsedTitles = used, Seed = actualSeed, StyleHint = account.ListingStyleHint, MarketplaceId = listing.MarketplaceId
        }, ct);
        var guard = ListingContent.TextGuard(product);
        suggestion.Title = guard.Sanitize(suggestion.Title);
        suggestion.Description = guard.Sanitize(suggestion.Description);
        if (suggestion.Title.Length is < 3 or > 80 || suggestion.Description.Length > 50000)
            throw new AppException(502, "AI trả nội dung không hợp lệ. Hãy nhập tay.", "ai_invalid_response");
        suggestion.UsedTitles = used;
        suggestion.TitleDiffPercent = 100 - TextSimilarity.WordOverlapPercent(suggestion.Title, product.Title);
        suggestion.DescriptionDiffPercent = 100 - TextSimilarity.WordOverlapPercent(suggestion.Description, product.Description);
        var overlap = used.Max(t => TextSimilarity.WordOverlapPercent(t, suggestion.Title));
        if (overlap > 70 && !suggestion.Warnings.Any(w => w.StartsWith("Biến thể còn giống bản gốc")))
            suggestion.Warnings.Add($"Biến thể còn giống bản gốc {overlap:0.##}%");
        return suggestion;
    }

    public async Task ApplyAsync(Listing listing, AiVariantSuggestion suggestion, string source)
    {
        if (listing.Status is not (ListingStatus.Draft or ListingStatus.Failed))
            throw new AppException(409, "Listing đã đăng, sửa nội dung trên eBay bằng Revise (đợt sau)", "listing_not_editable");
        if (source is not ("ai" or "heuristic" or "user")) throw new ArgumentException("Nguồn biến thể không hợp lệ.", nameof(source));
        var product = await db.Products.Include(p => p.Aspects).FirstAsync(p => p.Id == listing.ProductId && p.TeamId == listing.TeamId);
        var guard = ListingContent.TextGuard(product);
        var title = guard.Sanitize(suggestion.Title);
        var description = guard.Sanitize(suggestion.Description);
        if (title.Length is < 3 or > 80 || description.Length > 50000)
            throw new AppException(502, "AI trả nội dung không hợp lệ. Hãy nhập tay.", "ai_invalid_response");
        listing.Title = title;
        listing.Description = string.IsNullOrEmpty(description) ? null : description;
        listing.VariantSource = source;
        listing.VariantSeed = suggestion.Seed;
        listing.VariantGeneratedAt = DateTimeOffset.UtcNow;
        listing.UpdatedAt = DateTimeOffset.UtcNow;
    }
}

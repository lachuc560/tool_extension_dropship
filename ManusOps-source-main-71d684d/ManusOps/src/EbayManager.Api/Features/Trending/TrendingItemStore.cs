using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Trending.Research;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Trending;

public sealed class TrendingUpsertTally
{
    public int Created;
    public int Updated;
    /// <summary>Một lượt chỉ tính một lần thấy dù dòng xuất hiện ở nhiều nguồn (Trending + Autopilot, nhiều keyword…).</summary>
    public HashSet<Guid> Touched { get; } = [];
}

/// <summary>
/// Ghi listing thấy được vào TrendingItems cho mọi nguồn (ZIK Trending, Autopilot, keyword, seller, agent): không trùng,
/// không đổi Status, tính lại điểm. Một listing eBay chỉ có một dòng: dòng chưa rõ nhà cung cấp (Unknown) được nâng cấp khi nguồn
/// sau biết nhà cung cấp; nguồn chưa rõ nhà cung cấp gộp vào dòng đã có.
/// </summary>
public class TrendingItemStore
{
    private readonly AppDbContext _db;

    public TrendingItemStore(AppDbContext db) => _db = db;

    public async Task<IReadOnlyList<TrendingItem>> UpsertAsync(
        IReadOnlyList<TrendingItem> seen,
        DateTimeOffset now,
        TrendingUpsertTally tally,
        int? keywordScore,
        CancellationToken cancellationToken)
    {
        if (seen.Count == 0) return [];
        var ids = seen.Select(x => x.EbayItemId).Distinct().ToList();
        var existing = await _db.TrendingItems.Where(x => ids.Contains(x.EbayItemId)).ToListAsync(cancellationToken);
        // Nguồn không gắn keyword (Explorer, Best Selling…) thấy lại dòng của keyword: giữ phần điểm keyword khi tính lại.
        var keywordIds = keywordScore is null ? existing.Where(x => x.ResearchKeywordId is not null).Select(x => x.ResearchKeywordId!.Value).Distinct().ToList() : [];
        var keywordScores = keywordIds.Count == 0
            ? new Dictionary<Guid, int?>()
            : await _db.ResearchKeywords.Where(k => keywordIds.Contains(k.Id)).ToDictionaryAsync(k => k.Id, k => k.Score, cancellationToken);
        var saved = new List<TrendingItem>(seen.Count);
        foreach (var item in seen)
        {
            var current = Match(existing, item);
            if (current is null)
            {
                item.Id = Guid.NewGuid();
                item.FirstSeenAt = now;
                item.LastSeenAt = now;
                item.TimesSeen = 1;
                item.SalesUpdatedAt = item.Sales is null ? null : now;
                item.SupplierPriceAt = item.SupplierPrice is null ? null : now;
                item.Score = ResearchScoring.ProductScore(item, keywordScore);
                _db.TrendingItems.Add(item);
                existing.Add(item);
                tally.Touched.Add(item.Id);
                tally.Created++;
                saved.Add(item);
                continue;
            }

            if (current.Supplier == TrendingSupplier.Unknown && item.Supplier != TrendingSupplier.Unknown)
            {
                current.Supplier = item.Supplier;
            }

            TrendingMapper.Merge(current, item, now);
            current.LastSeenAt = now;
            current.Score = ResearchScoring.ProductScore(current,
                keywordScore ?? (current.ResearchKeywordId is { } kid ? keywordScores.GetValueOrDefault(kid) : null));
            if (tally.Touched.Add(current.Id))
            {
                current.TimesSeen++;
                tally.Updated++;
            }

            saved.Add(current);
        }

        await _db.SaveChangesAsync(cancellationToken);
        return saved;
    }

    /// <summary>Đúng nhà cung cấp trước; nguồn chưa rõ nhà cung cấp lấy dòng hạng cao nhất; nguồn biết nhà cung cấp nâng dòng Unknown.</summary>
    public static TrendingItem? Match(IEnumerable<TrendingItem> existing, TrendingItem item)
    {
        var sameListing = existing.Where(x => x.EbayItemId == item.EbayItemId).ToList();
        if (sameListing.Count == 0) return null;
        var exact = sameListing.FirstOrDefault(x => x.Supplier == item.Supplier);
        if (exact is not null) return exact;
        if (item.Supplier == TrendingSupplier.Unknown) return sameListing.OrderByDescending(x => TrendingMapper.Rank(x.Origin)).First();
        return sameListing.FirstOrDefault(x => x.Supplier == TrendingSupplier.Unknown);
    }
}

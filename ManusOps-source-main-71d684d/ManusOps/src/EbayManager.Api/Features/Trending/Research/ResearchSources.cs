using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Integrations.Zik;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Trending.Research;

public record ResearchSourcesResult(int Niches, int EventKeywords, int BestSellers, int Sellers, int Catalog, int Bumped);

/// <summary>
/// Nạp kho tự động: ngách / sự kiện / bán chạy tuần / seller nóng của ZIK (sau mỗi lượt đồng bộ 6 giờ) và cụm từ trong
/// tên sản phẩm của kho + quét lại ngẫu nhiên keyword nguội (mỗi đêm). Lỗi một nguồn không chặn nguồn khác.
/// </summary>
public class ResearchSources
{
    public const int EventHorizonDays = 60;
    public const int CatalogPerNight = 300;
    public const int RandomColdPerNight = 50;

    private readonly AppDbContext _db;
    private readonly IZikClient _zik;
    private readonly ResearchCatalog _catalog;
    private readonly TrendingItemStore _items;
    private readonly AgentTaskService _tasks;
    private readonly ILogger<ResearchSources> _logger;
    private readonly TimeProvider _time;

    public ResearchSources(AppDbContext db, IZikClient zik, ResearchCatalog catalog, AgentTaskService tasks, TrendingItemStore items,
        ILogger<ResearchSources> logger, TimeProvider time)
    {
        _db = db;
        _zik = zik;
        _catalog = catalog;
        _items = items;
        _tasks = tasks;
        _logger = logger;
        _time = time;
    }

    public async Task<ResearchSourcesResult> RefreshFromZikAsync(CancellationToken cancellationToken)
    {
        if (!_zik.IsConfigured) return new(0, 0, 0, 0, 0, 0);
        var connection = await _db.GetZikConnectionAsync(cancellationToken);
        if (connection.LoginBlocked) return new(0, 0, 0, 0, 0, 0);
        var now = _time.GetUtcNow();
        if (ZikYield.ActiveUntil(connection, now) is not null) return new(0, 0, 0, 0, 0, 0);
        var context = new ResearchAddContext(now, BumpExisting: true);
        int niches = 0, events = 0, best = 0, sellers = 0, bumped = 0;

        var nicheList = await TryAsync("ngách", () => _zik.GetTrendingNichesAsync(cancellationToken));
        if (nicheList is not null)
        {
            var result = await _catalog.AddKeywordsAsync(
                nicheList.Select(n => new KeywordCandidate(n.Keyword, Detail: n.IsFire ? "Ngách ZIK đang nóng" : "Ngách ZIK", Priority: n.IsFire ? 6 : 4)),
                ResearchKeywordSource.ZikNiche, context, cancellationToken);
            niches = result.Added;
            bumped += result.Bumped;
        }

        var eventList = await TryAsync("sự kiện", () => _zik.GetUpcomingEventsAsync(cancellationToken));
        if (eventList is not null)
        {
            var today = DateOnly.FromDateTime(now.UtcDateTime);
            var candidates = eventList
                .Where(e => e.Date is { } d && d >= today && d <= today.AddDays(EventHorizonDays))
                .SelectMany(e => e.Keywords.Select(k => new KeywordCandidate(k,
                    Detail: $"{e.Name} ({e.Date:dd/MM})",
                    Priority: e.Date!.Value <= today.AddDays(30) ? 7 : 5)));
            var result = await _catalog.AddKeywordsAsync(candidates, ResearchKeywordSource.ZikEvent, context, cancellationToken);
            events = result.Added;
            bumped += result.Bumped;
        }

        var weekly = await TryAsync("bán chạy tuần", () => _zik.GetWeeklyBestSellersAsync(cancellationToken));
        if (weekly is not null)
        {
            var result = await _catalog.AddKeywordsAsync(
                weekly.Select(w => KeywordText.ShortKeyword(w.Title)).Where(k => k is not null)
                    .Select(k => new KeywordCandidate(k!, Detail: "Bán chạy tuần trên eBay (ZIK)", Priority: 3)),
                ResearchKeywordSource.ZikBestSeller, context, cancellationToken);
            best = result.Added;
        }

        var bestSelling = await TryAsync("bán chạy 48 giờ", () => _zik.GetBestSellingItemsAsync(cancellationToken));
        if (bestSelling is not null)
        {
            var result = await _catalog.AddKeywordsAsync(
                bestSelling.Select(b => KeywordText.ShortKeyword(b.Title)).Where(k => k is not null)
                    .Select(k => new KeywordCandidate(k!, Detail: "Bán chạy 48 giờ trên eBay (ZIK)", Priority: 3)),
                ResearchKeywordSource.ZikBestSeller, context, cancellationToken);
            best += result.Added;
            // Listing giá hợp dropship, bỏ shop chính hãng ("…_official") — tìm hàng Amazon sau (CatalogRunner).
            var items = bestSelling
                .Where(b => b.Price >= connection.ResearchMinPrice && b.Price <= connection.ResearchMaxPrice
                    && b.Seller?.Contains("official", StringComparison.OrdinalIgnoreCase) != true)
                .Select(TrendingMapper.FromBestSelling)
                .ToList();
            await _items.UpsertAsync(items, now, new TrendingUpsertTally(), keywordScore: null, cancellationToken);
        }

        var hotSellers = await TryAsync("seller nóng", () => _zik.GetTrendingSellersAsync(cancellationToken));
        if (hotSellers is not null)
        {
            var result = await _catalog.AddSellersAsync(
                hotSellers.Select(s => new SellerCandidate(s.SellerName, Detail: s.IsFire ? "Seller ZIK đang nóng" : "Seller ZIK", Priority: 4)),
                ResearchSellerSource.ZikTrending, context, cancellationToken);
            sellers = result.Added;
        }

        connection.ResearchSourcesRefreshedAt = now;
        await _db.SaveChangesAsync(cancellationToken);
        return new ResearchSourcesResult(niches, events, best, sellers, 0, bumped);
    }

    /// <summary>Mỗi đêm: cụm từ lặp ≥2 lần trong tên sản phẩm của kho → keyword Catalog; bốc ngẫu nhiên keyword nguội quét lại; dọn việc agent quá hạn.</summary>
    public async Task<ResearchSourcesResult> NightlyAsync(CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow();
        var connection = await _db.GetZikConnectionAsync(cancellationToken);

        var titles = await _db.Products.AsNoTracking().Where(p => p.Channel == CatalogChannel.Dropship).Select(p => p.Title)
            .Concat(_db.SourceProducts.AsNoTracking().Where(s => s.Channel == CatalogChannel.Dropship).Select(s => s.Title))
            .ToListAsync(cancellationToken);
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var title in titles)
        {
            foreach (var phrase in KeywordText.Phrases(title, 2, 3)) counts[phrase] = counts.GetValueOrDefault(phrase) + 1;
        }

        var catalog = await _catalog.AddKeywordsAsync(
            counts.Where(c => c.Value >= 2).OrderByDescending(c => c.Value).Take(CatalogPerNight)
                .Select(c => new KeywordCandidate(c.Key, Detail: $"Lặp {c.Value} lần trong kho", Priority: 1)),
            ResearchKeywordSource.Catalog, new ResearchAddContext(now), cancellationToken);
        connection.CatalogHarvestedAt = now;

        // Keyword nguội vẫn được kiểm lại sớm theo vòng ngẫu nhiên — thị trường đổi nhanh hơn chu kỳ 21 ngày.
        var weekAgo = now.AddDays(-7);
        var cold = await _db.ResearchKeywords
            .Where(k => k.Status == ResearchStatus.Active && k.Heat == ResearchHeat.Cold && k.LastRunAt < weekAgo && k.NextRunAt > now)
            .OrderBy(k => Guid.NewGuid())
            .Take(RandomColdPerNight)
            .ToListAsync(cancellationToken);
        foreach (var keyword in cold) keyword.NextRunAt = now;

        await _tasks.ReleaseExpiredAsync(now, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        await RescoreOpenItemsAsync(cancellationToken);
        return new ResearchSourcesResult(0, 0, 0, 0, catalog.Added, cold.Count);
    }

    /// <summary>Tính lại điểm mọi sản phẩm đang mở (đổi công thức, điểm keyword đổi…) — từng lô 1.000 dòng.</summary>
    public async Task<int> RescoreOpenItemsAsync(CancellationToken cancellationToken)
    {
        var keywordScores = await _db.ResearchKeywords.AsNoTracking().Where(k => k.Score != null)
            .ToDictionaryAsync(k => k.Id, k => k.Score, cancellationToken);
        var changed = 0;
        for (var offset = 0; ; offset += 1000)
        {
            var batch = await _db.TrendingItems
                .Where(i => i.Status == TrendingStatus.New || i.Status == TrendingStatus.Shortlisted)
                .OrderBy(i => i.Id).Skip(offset).Take(1000).ToListAsync(cancellationToken);
            if (batch.Count == 0) break;
            foreach (var item in batch)
            {
                var score = ResearchScoring.ProductScore(item, item.ResearchKeywordId is { } kid ? keywordScores.GetValueOrDefault(kid) : null);
                if (score == item.Score) continue;
                item.Score = score;
                changed++;
            }

            await _db.SaveChangesAsync(cancellationToken);
            _db.ChangeTracker.Clear();
        }

        return changed;
    }

    private async Task<T?> TryAsync<T>(string what, Func<Task<T>> action) where T : class
    {
        try
        {
            return await action();
        }
        catch (ZikException ex)
        {
            _logger.LogWarning("Không lấy được {What} từ ZIK ({Code}): {Message}", what, ex.Code, ex.Message);
            return null;
        }
    }
}

using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Integrations.Zik;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Trending.Research;

public record ResearchTickResult(int Keywords, int Sellers, int ItemsSaved, string? StoppedBecause);

/// <summary>
/// Quét liên tục kho keyword / seller bằng ZIK Category + Competitor Research (không tính lượt): giữ nhịp
/// (ResearchIntervalSeconds), trần mỗi ngày, tạm dừng 30 phút khi ZIK lỗi. Mỗi lượt ghi ResearchRun (giữ vĩnh viễn),
/// cập nhật điểm/nhiệt, lưu listing bán chạy vào TrendingItems, tự mở rộng kho và tạo việc Terapeak / tìm nguồn cho agent.
/// </summary>
public class ResearchRunner
{
    public static readonly TimeSpan ErrorPause = TimeSpan.FromMinutes(30);
    public const int KeywordItemsPerRun = 10;
    public const int SellerItemsPerRun = 15;
    public const int ExpansionPerRun = 10;
    public const int ExpansionDailyCap = 500;
    public const int SellerDiscoveryDailyCap = 50;
    public const int SellerKeywordDailyCap = 300;
    private static readonly TimeSpan TerapeakRefresh = TimeSpan.FromDays(14);

    private readonly AppDbContext _db;
    private readonly IZikClient _zik;
    private readonly TrendingItemStore _items;
    private readonly ResearchCatalog _catalog;
    private readonly AgentTaskService _tasks;
    private readonly ILogger<ResearchRunner> _logger;
    private readonly TimeProvider _time;

    public ResearchRunner(AppDbContext db, IZikClient zik, TrendingItemStore items, ResearchCatalog catalog, AgentTaskService tasks,
        ILogger<ResearchRunner> logger, TimeProvider time)
    {
        _db = db;
        _zik = zik;
        _items = items;
        _catalog = catalog;
        _tasks = tasks;
        _logger = logger;
        _time = time;
    }

    /// <summary>
    /// Chạy tới khi hết việc đến hạn, hết <paramref name="maxCalls"/>, chạm trần ngày, hoặc lệnh kế tiếp rơi quá <paramref name="window"/>.
    /// <paramref name="pause"/> là hàm chờ giữa hai lệnh (job thật: Task.Delay; test: không chờ).
    /// </summary>
    public async Task<ResearchTickResult> RunAsync(int maxCalls, TimeSpan window, Func<TimeSpan, CancellationToken, Task> pause, CancellationToken cancellationToken)
    {
        var connection = await _db.GetZikConnectionAsync(cancellationToken);
        if (!_zik.IsConfigured) return new(0, 0, 0, "not_configured");
        if (!connection.ResearchEnabled) return new(0, 0, 0, "disabled");
        if (connection.LoginBlocked) return new(0, 0, 0, "login_blocked");
        var started = _time.GetUtcNow();
        if (connection.ResearchPausedUntil > started) return new(0, 0, 0, "paused");
        if (ZikYield.ActiveUntil(connection, started) is not null) return new(0, 0, 0, "yielded");

        var deadline = started + window;
        int keywords = 0, sellers = 0, saved = 0, calls = 0, badResponses = 0, dbErrors = 0;
        string? stopped = null;
        while (calls < maxCalls)
        {
            var now = _time.GetUtcNow();
            if (now >= deadline)
            {
                stopped = "window"; // lệnh ZIK chậm hơn nhịp: dừng đúng hạn để job phút sau không phải chờ khóa
                break;
            }

            ResetDailyCounter(connection, now);
            if (connection.ResearchCallsToday >= connection.ResearchDailyCap)
            {
                stopped = "daily_cap";
                break;
            }

            var interval = TimeSpan.FromSeconds(Math.Clamp(connection.ResearchIntervalSeconds, 5, 120));
            if (connection.ResearchLastCallAt is { } last && last + interval > now)
            {
                var wait = last + interval - now;
                if (now + wait > deadline)
                {
                    stopped = "window";
                    break;
                }

                await pause(wait, cancellationToken);
            }

            var (keyword, seller) = await NextWorkAsync(calls, _time.GetUtcNow(), cancellationToken);
            if (keyword is null && seller is null)
            {
                stopped = "no_work";
                break;
            }

            calls++;
            connection.ResearchLastCallAt = _time.GetUtcNow();
            connection.ResearchCallsToday++;
            try
            {
                if (keyword is not null)
                {
                    saved += await RunKeywordAsync(keyword, connection, cancellationToken);
                    keywords++;
                }
                else
                {
                    saved += await RunSellerAsync(seller!, connection, cancellationToken);
                    sellers++;
                }

                badResponses = 0;
                connection.ResearchLastError = null;
                await _db.SaveChangesAsync(cancellationToken);
            }
            catch (ZikException ex) when (ex.Code == "bad_response" && ++badResponses < 3)
            {
                // Một keyword/shop ZIK không trả được (tên lạ) — dời nó 7 ngày, đi tiếp; 3 lần liền thì coi là ZIK đổi dạng → dừng.
                _logger.LogWarning("ZIK không trả được nghiên cứu cho {What}: {Message}", keyword?.Keyword ?? seller!.SellerName, ex.Message);
                MarkFailed(keyword, seller, ex.Message, TimeSpan.FromDays(7));
                await _db.SaveChangesAsync(cancellationToken);
            }
            catch (ZikException ex) when (ex.IsSessionYield || ex.Code == "rate_limited")
            {
                // Minsu vừa đăng nhập ZIK trên trình duyệt, hoặc ZIK báo gọi quá nhanh (bộ điều tốc chung tự nghỉ 10 phút):
                // không phải lỗi của keyword/seller — để nguyên hạn, dừng lượt.
                _logger.LogInformation("Nghiên cứu ZIK dừng: {Message}", ex.Message);
                await _db.SaveChangesAsync(cancellationToken);
                stopped = ex.IsSessionYield ? "yielded" : ex.Code;
                break;
            }
            catch (ZikException ex)
            {
                _logger.LogWarning("Nghiên cứu ZIK tạm dừng 30 phút ({Code}): {Message}", ex.Code, ex.Message);
                MarkFailed(keyword, seller, ex.Message, TimeSpan.FromHours(1));
                connection.ResearchPausedUntil = _time.GetUtcNow() + ErrorPause;
                connection.ResearchLastError = Shorten($"{ex.Message}");
                await _db.SaveChangesAsync(cancellationToken);
                stopped = ex.Code;
                break;
            }
            catch (DbUpdateException ex)
            {
                // Va dữ liệu với lượt đồng bộ / agent chạy song song (thường là thoáng qua): dời việc này 1 giờ, đi tiếp;
                // lỗi DB lần thứ hai trong cùng lượt thì coi là DB có vấn đề → tạm dừng 30 phút.
                _logger.LogError(ex, "Nghiên cứu ZIK không lưu được dữ liệu cho {What}", keyword?.Keyword ?? seller?.SellerName);
                var keywordId = keyword?.Id;
                var sellerId = seller?.Id;
                _db.ChangeTracker.Clear();
                connection = await _db.GetZikConnectionAsync(cancellationToken);
                var failedKeyword = keywordId is { } kid ? await _db.ResearchKeywords.FirstOrDefaultAsync(k => k.Id == kid, cancellationToken) : null;
                var failedSeller = sellerId is { } sid ? await _db.ResearchSellers.FirstOrDefaultAsync(s => s.Id == sid, cancellationToken) : null;
                MarkFailed(failedKeyword, failedSeller, "Không lưu được dữ liệu lượt này (xem log máy chủ).", TimeSpan.FromHours(1));
                connection.ResearchLastCallAt = _time.GetUtcNow();
                ResetDailyCounter(connection, _time.GetUtcNow());
                connection.ResearchCallsToday++;
                if (++dbErrors >= 2)
                {
                    connection.ResearchLastError = "Không lưu được dữ liệu nghiên cứu (xem log máy chủ).";
                    connection.ResearchPausedUntil = _time.GetUtcNow() + ErrorPause;
                    stopped = "db_error";
                }

                await _db.SaveChangesAsync(cancellationToken);
                if (stopped is not null) break;
            }
        }

        if (calls >= maxCalls) stopped ??= "max_calls";
        if (keywords + sellers > 0)
        {
            await ResearchStats.SnapshotAsync(_db, _time.GetUtcNow(), cancellationToken);
            await _db.SaveChangesAsync(cancellationToken);
        }

        return new ResearchTickResult(keywords, sellers, saved, stopped);
    }

    /// <summary>Mỗi 4 lệnh có 1 lệnh dành cho seller (nếu có seller đến hạn) để keyword không chiếm hết nhịp.</summary>
    private async Task<(ResearchKeyword?, ResearchSeller?)> NextWorkAsync(int callIndex, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var keyword = await _db.ResearchKeywords
            .Where(k => k.Status == ResearchStatus.Active && k.NextRunAt <= now)
            .OrderByDescending(k => k.Priority).ThenBy(k => k.NextRunAt).ThenBy(k => k.Id)
            .FirstOrDefaultAsync(cancellationToken);
        var seller = await _db.ResearchSellers
            .Where(s => s.Status == ResearchStatus.Active && s.NextRunAt <= now)
            .OrderByDescending(s => s.Priority).ThenBy(s => s.NextRunAt).ThenBy(s => s.Id)
            .FirstOrDefaultAsync(cancellationToken);
        var sellerTurn = callIndex % 4 == 3;
        return sellerTurn ? (seller is null ? (keyword, null) : (null, seller)) : (keyword is null ? (null, seller) : (keyword, null));
    }

    private async Task<int> RunKeywordAsync(ResearchKeyword keyword, ZikConnection settings, CancellationToken cancellationToken)
    {
        var result = await _zik.GetKeywordResearchAsync(keyword.Keyword, cancellationToken);
        var now = _time.GetUtcNow();
        keyword.ZikPreviousSales = keyword.ZikSales;
        keyword.ZikSales = result.TotalSales;
        keyword.ZikListingsWithSales = result.ListingsWithSales;
        keyword.ZikListingsReturned = result.ListingsReturned;
        keyword.ZikTotalListings = result.TotalListings;
        keyword.ZikAveragePrice = result.AveragePrice is { } avg ? Math.Round(avg, 2) : null;
        keyword.ZikSellers = result.Listings.Where(l => l.Seller is not null).Select(l => l.Seller!.ToLowerInvariant()).Distinct().Count();
        keyword.ZikAmazonDropshipListings = result.Listings.Count(l => l.IsAmazonDropship);
        keyword.LastRunAt = now;
        keyword.RunCount++;
        keyword.LastError = null;
        ApplyKeywordScore(keyword, now);
        // Lượt quét lại của keyword nóng đi trước keyword mới của agent (ưu tiên 2) để không lỡ "đang lên".
        keyword.Priority = keyword.Heat switch { ResearchHeat.Hot => 3, ResearchHeat.Warm => 1, _ => 0 };

        var picks = result.Listings
            .Where(l => l.Sales >= settings.ResearchMinItemSales && l.Price >= settings.ResearchMinPrice && l.Price <= settings.ResearchMaxPrice)
            .OrderByDescending(l => l.Sales)
            .Take(KeywordItemsPerRun)
            .Select(l => TrendingMapper.FromKeywordListing(l, keyword))
            .ToList();
        var tally = new TrendingUpsertTally();
        var saved = await _items.UpsertAsync(picks, now, tally, keyword.Score, cancellationToken);

        _db.ResearchRuns.Add(new ResearchRun
        {
            Id = Guid.NewGuid(),
            Source = ResearchRunSource.ZikKeyword,
            KeywordId = keyword.Id,
            RanAt = now,
            Day = DateOnly.FromDateTime(now.UtcDateTime),
            Sales = result.TotalSales,
            ListingsWithSales = result.ListingsWithSales,
            ListingsReturned = result.ListingsReturned,
            TotalListings = result.TotalListings,
            Sellers = keyword.ZikSellers,
            AveragePrice = keyword.ZikAveragePrice,
            AmazonDropshipListings = keyword.ZikAmazonDropshipListings,
            Score = keyword.Score,
            ItemsSaved = saved.Count,
            ItemsCreated = tally.Created
        });

        if (keyword.Heat is ResearchHeat.Hot or ResearchHeat.Warm && (keyword.TerapeakAt is null || keyword.TerapeakAt < now - TerapeakRefresh))
        {
            await _tasks.EnsureTerapeakTaskAsync(keyword, keyword.Heat == ResearchHeat.Hot ? 5 : 1, null, cancellationToken);
        }

        // Giao agent ngay cho sản phẩm nóng; CatalogRunner tìm bằng ZIK song song và đóng việc khi thấy hàng trước.
        foreach (var item in saved.Where(i => i.Score >= ResearchScoring.HotFrom && i.SupplierItemId is null && i.Status is TrendingStatus.New or TrendingStatus.Shortlisted))
        {
            await _tasks.EnsureAmazonMatchTaskAsync(item, item.Score ?? 0, null, cancellationToken);
        }

        if (keyword.Heat == ResearchHeat.Hot)
        {
            await ExpandFromListingsAsync(keyword, result, now, cancellationToken);
        }

        return saved.Count;
    }

    private async Task<int> RunSellerAsync(ResearchSeller seller, ZikConnection settings, CancellationToken cancellationToken)
    {
        var result = await _zik.GetSellerResearchAsync(seller.SellerName, cancellationToken);
        var now = _time.GetUtcNow();
        seller.PreviousQuantitySold = seller.QuantitySold;
        seller.ActiveListings = result.ActiveListings;
        seller.SellThroughPercent = result.SellThroughPercent is { } st ? Math.Round(Math.Clamp(st, 0, 10_000), 2) : null;
        seller.QuantitySold = result.QuantitySold;
        seller.TotalEarnings = result.TotalEarnings is { } earn ? Math.Round(earn, 2) : null;
        seller.AveragePrice = result.AveragePrice is { } avg ? Math.Round(avg, 2) : null;
        seller.Feedback = result.Feedback;
        seller.CountryCode = TrendingMapper.Trim(result.CountryCode, 8);
        seller.IsAmazonDropship = result.IsAmazonDropship;
        seller.IsWalmartDropship = result.IsWalmartDropship;
        seller.IsAliDropship = result.IsAliDropship;
        seller.LastRunAt = now;
        seller.RunCount++;
        seller.LastError = null;
        seller.Priority = 0;
        seller.Score = ResearchScoring.SellerScore(seller);
        seller.Heat = ResearchScoring.Heat(seller.Score);
        seller.NextRunAt = now + ResearchScoring.SellerRescanAfter(seller.Heat);

        var picks = result.Listings
            .Where(l => (l.Sales30d ?? 0) >= settings.ResearchMinItemSales && l.Price >= settings.ResearchMinPrice && l.Price <= settings.ResearchMaxPrice)
            .OrderByDescending(l => l.Sales30d)
            .Take(SellerItemsPerRun)
            .Select(l => TrendingMapper.FromSellerListing(l, result))
            .ToList();
        var tally = new TrendingUpsertTally();
        var saved = await _items.UpsertAsync(picks, now, tally, null, cancellationToken);

        _db.ResearchRuns.Add(new ResearchRun
        {
            Id = Guid.NewGuid(),
            Source = ResearchRunSource.ZikSeller,
            SellerId = seller.Id,
            RanAt = now,
            Day = DateOnly.FromDateTime(now.UtcDateTime),
            Sales = result.QuantitySold,
            ListingsReturned = result.Listings.Count,
            ListingsWithSales = result.Listings.Count(l => (l.Sales30d ?? 0) > 0),
            TotalListings = result.ActiveListings,
            AveragePrice = seller.AveragePrice,
            SellThroughPercent = seller.SellThroughPercent,
            Revenue = seller.TotalEarnings,
            Score = seller.Score,
            ItemsSaved = saved.Count,
            ItemsCreated = tally.Created
        });

        // Shop nóng: tên listing bán chạy nhất thành keyword mới để quét cả thị trường quanh nó.
        if (seller.Heat == ResearchHeat.Hot
            && await _catalog.CountAddedTodayAsync(ResearchKeywordSource.Seller, now, cancellationToken) < SellerKeywordDailyCap)
        {
            var candidates = result.Listings.OrderByDescending(l => l.Sales30d ?? 0).Take(5)
                .Select(l => KeywordText.ShortKeyword(l.Title))
                .Where(k => k is not null)
                .Select(k => new KeywordCandidate(k!, Detail: seller.SellerName));
            await _catalog.AddKeywordsAsync(candidates, ResearchKeywordSource.Seller, new ResearchAddContext(now), cancellationToken);
        }

        return saved.Count;
    }

    /// <summary>Keyword nóng: cụm 2–4 từ lặp trong ≥3/20 tên listing bán chạy → keyword mới; seller bán ≥100 → theo dõi.</summary>
    private async Task ExpandFromListingsAsync(ResearchKeyword keyword, ZikKeywordResearch result, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var top = result.Listings.OrderByDescending(l => l.Sales).Take(20).ToList();
        if (await _catalog.CountAddedTodayAsync(ResearchKeywordSource.Expansion, now, cancellationToken) < ExpansionDailyCap)
        {
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var listing in top.Where(l => l.Title is not null))
            {
                foreach (var phrase in KeywordText.Phrases(listing.Title!)) counts[phrase] = counts.GetValueOrDefault(phrase) + 1;
            }

            var candidates = counts
                .Where(c => c.Value >= 3 && c.Key != keyword.Keyword)
                .OrderByDescending(c => c.Value).ThenByDescending(c => c.Key.Length)
                .Take(ExpansionPerRun)
                .Select(c => new KeywordCandidate(c.Key, Detail: keyword.Keyword));
            await _catalog.AddKeywordsAsync(candidates, ResearchKeywordSource.Expansion, new ResearchAddContext(now), cancellationToken);
        }

        if (await _catalog.CountSellersAddedTodayAsync(ResearchSellerSource.Keyword, now, cancellationToken) < SellerDiscoveryDailyCap)
        {
            var sellers = top.Where(l => l.Sales >= 100 && l.Seller is not null)
                .GroupBy(l => l.Seller!.ToLowerInvariant())
                .OrderByDescending(g => g.Sum(l => l.Sales))
                .Take(3)
                .Select(g => new SellerCandidate(g.Key, Detail: keyword.Keyword));
            await _catalog.AddSellersAsync(sellers, ResearchSellerSource.Keyword, new ResearchAddContext(now), cancellationToken);
        }
    }

    /// <summary>Tính lại điểm, nhiệt, hẹn quét lại của keyword (dùng chung cho lượt ZIK và kết quả Terapeak).</summary>
    public static void ApplyKeywordScore(ResearchKeyword keyword, DateTimeOffset now)
    {
        var score = ResearchScoring.KeywordScore(keyword, now);
        if (score != keyword.Score) keyword.PreviousScore = keyword.Score;
        keyword.Score = score;
        keyword.Heat = ResearchScoring.Heat(score);
        if (keyword.Heat == ResearchHeat.Hot) keyword.HotSince ??= now;
        else keyword.HotSince = null;
        if (keyword.LastRunAt is { } ran) keyword.NextRunAt = ran + ResearchScoring.KeywordRescanAfter(keyword.Heat);
    }

    private void MarkFailed(ResearchKeyword? keyword, ResearchSeller? seller, string message, TimeSpan retryAfter)
    {
        var next = _time.GetUtcNow() + retryAfter;
        if (keyword is not null)
        {
            keyword.LastError = Shorten(message);
            keyword.NextRunAt = next;
        }

        if (seller is not null)
        {
            seller.LastError = Shorten(message);
            seller.NextRunAt = next;
        }
    }

    private static void ResetDailyCounter(ZikConnection connection, DateTimeOffset now)
    {
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        if (connection.ResearchCallsDate == today) return;
        connection.ResearchCallsDate = today;
        connection.ResearchCallsToday = 0;
    }

    private static string Shorten(string message) => message.Length <= 500 ? message : message[..500];
}

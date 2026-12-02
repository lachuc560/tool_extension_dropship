using System.Collections.Concurrent;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Integrations.Zik;
using Hangfire;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Trending.Research;

public record CatalogTickResult(int ExplorerPages, int AmazonChecks, int AmazonFound, int ItemsSaved, string? StoppedBecause, int PricesRefreshed = 0,
    int WalmartChecks = 0, int WalmartFound = 0, int Calls = 0)
{
    public static CatalogTickResult Stopped(string reason) => new(0, 0, 0, 0, reason);

    public CatalogTickResult Add(CatalogTickResult other) => new(ExplorerPages + other.ExplorerPages, AmazonChecks + other.AmazonChecks, AmazonFound + other.AmazonFound,
        ItemsSaved + other.ItemsSaved, StoppedBecause, PricesRefreshed + other.PricesRefreshed, WalmartChecks + other.WalmartChecks, WalmartFound + other.WalmartFound,
        Calls + other.Calls);
}

/// <summary>Luồng kéo kho chạy song song trong một lượt (mỗi luồng một DbContext riêng).</summary>
public enum CatalogLane
{
    Explorer,
    Amazon,
    Walmart,
    Price
}

/// <summary>Phần dùng chung của các luồng trong một lượt: hạn giờ, ngân sách lệnh còn lại trong ngày, sản phẩm đã có luồng nhận, tín hiệu dừng.</summary>
public sealed class CatalogTick
{
    private readonly ConcurrentDictionary<Guid, byte> _claimed = new();
    private int _callsLeft;
    private int _taken;
    private string? _stop;

    public CatalogTick(int callsLeft, DateTimeOffset deadline, int maxCallsPerLane)
    {
        _callsLeft = Math.Max(0, callsLeft);
        Deadline = deadline;
        MaxCallsPerLane = maxCallsPerLane;
    }

    public DateTimeOffset Deadline { get; }
    public int MaxCallsPerLane { get; }
    public int Taken => Volatile.Read(ref _taken);
    public string? StopReason => Volatile.Read(ref _stop);

    /// <summary>Giữ chỗ một lệnh trong trần ngày; hết trần → false.</summary>
    public bool TryTake()
    {
        while (true)
        {
            var left = Volatile.Read(ref _callsLeft);
            if (left <= 0) return false;
            if (Interlocked.CompareExchange(ref _callsLeft, left - 1, left) != left) continue;
            Interlocked.Increment(ref _taken);
            return true;
        }
    }

    /// <summary>Lệnh thứ hai trong cùng một lần tìm (Amazon không có → hỏi Walmart): luôn tính, có thể vượt trần một lệnh.</summary>
    public void TakeExtra()
    {
        Interlocked.Decrement(ref _callsLeft);
        Interlocked.Increment(ref _taken);
    }

    public bool Claim(Guid id) => _claimed.TryAdd(id, 0);

    private int _failedLanes;

    /// <summary>Một luồng vừa lỗi 3 lần liền; trả số luồng đã như vậy trong lượt.</summary>
    public int LaneFailed() => Interlocked.Increment(ref _failedLanes);

    public List<Guid> Claimed() => _claimed.Keys.ToList();

    /// <summary>Một luồng gặp lỗi chung (ZIK báo quá nhanh, nhường phiên, lỗi dồn) → mọi luồng dừng ở lệnh kế.</summary>
    public void Stop(string reason) => Interlocked.CompareExchange(ref _stop, reason, null);
}

/// <summary>
/// Kéo kho sản phẩm từ ZIK bằng các công cụ không trừ lượt (thử 2026-10-11): Product Explorer (listing eBay US đang dropship từ Amazon US /
/// Walmart, quét lần lượt danh mục × khoảng giá mỗi ngày), "Find item on Amazon / Walmart" (mã, giá, Prime, còn hàng) và cập nhật giá hằng ngày.
/// Mỗi phút một lượt: các luồng Explorer · Amazon ×2 · Walmart · Giá chạy song song; nhịp gửi do <see cref="ZikPacer"/> chung của tiến trình.
/// Trần ngày riêng, khoảng nghỉ khi lỗi riêng; dùng chung công tắc "quét liên tục" và nhường phiên với bộ quét keyword.
/// </summary>
public class CatalogRunner
{
    public const int ExplorerSellersPerPage = 10;
    public const int ExplorerSellerDailyCap = 300;
    public const int MaxPagesPerCategory = 11; // ZIK trả tối đa ~11 trang × 100 cho một bộ lọc → chia khoảng giá để lấy được nhiều hơn
    public const int PageSize = 100;
    public static readonly TimeSpan SweepEvery = TimeSpan.FromHours(20);
    public static readonly TimeSpan AmazonRecheckAfter = TimeSpan.FromDays(14);
    public static readonly TimeSpan PriceRefreshEvery = TimeSpan.FromHours(20); // "mỗi ngày" — 20 giờ để vòng không trôi dần
    public const string FoundBy = "ZIK";

    /// <summary>Các luồng của một lượt: Explorer, hai luồng Amazon (một luồng ưu tiên sản phẩm từ keyword / shop / Terapeak), Walmart, cập nhật giá.</summary>
    public static readonly IReadOnlyList<(CatalogLane Lane, int Slot)> AllLanes =
        [(CatalogLane.Explorer, 0), (CatalogLane.Amazon, 0), (CatalogLane.Amazon, 1), (CatalogLane.Walmart, 0), (CatalogLane.Price, 0)];

    /// <summary>Danh mục cấp 1 eBay US hợp dropship từ Amazon — đúng tên trên trang Product Explorer của ZIK.</summary>
    public static readonly string[] Categories =
    [
        "Home & Garden", "Pet Supplies", "Health & Beauty", "Toys & Hobbies", "Sporting Goods", "Baby",
        "Consumer Electronics", "Cell Phones & Accessories", "Computers/Tablets & Networking", "Cameras & Photos",
        "Clothing, Shoes & Accessories", "Jewelry & Watches", "Crafts", "Business & Industrial", "eBay Motors",
        "Musical Instruments & Gear", "Video Games & Consoles", "Collectibles", "Dolls & Bears", "Books & Magazines",
        "Movies & TV", "Music"
    ];

    /// <summary>Mốc chia khoảng giá (trong khoảng giá cài đặt): mỗi bộ lọc ZIK chỉ trả ~1.100 listing, chia giá thì mỗi danh mục lấy được nhiều lần hơn.</summary>
    public static readonly decimal[] BandEdges = [20m, 35m, 60m, 100m];

    public static IReadOnlyList<(decimal Min, decimal Max)> PriceBands(decimal min, decimal max)
    {
        var edges = new List<decimal> { min };
        edges.AddRange(BandEdges.Where(e => e > min && e < max));
        edges.Add(max);
        return edges.Zip(edges.Skip(1), (low, high) => (low, high)).ToList();
    }

    private static IReadOnlyList<(decimal Min, decimal Max)> Bands(ZikConnection c) => PriceBands(c.ResearchMinPrice, c.ResearchMaxPrice);

    /// <summary>Một vòng: hàng dropship từ Amazon US (mọi danh mục × khoảng giá) rồi từ Walmart.</summary>
    public static int SweepSteps(ZikConnection c) => 2 * Categories.Length * Bands(c).Count;

    public static (string Category, bool Walmart, decimal Min, decimal Max) Step(ZikConnection c, int index)
    {
        var bands = Bands(c);
        var perSupplier = Categories.Length * bands.Count;
        var i = Math.Clamp(index, 0, 2 * perSupplier - 1);
        var rest = i % perSupplier;
        var (min, max) = bands[rest % bands.Count];
        return (Categories[rest / bands.Count], i >= perSupplier, min, max);
    }

    public static string StepLabel(ZikConnection c, int index)
    {
        var (category, walmart, min, max) = Step(c, index);
        return $"{category} · ${min:0.##}–{max:0.##}{(walmart ? " · Walmart" : "")}";
    }

    private readonly AppDbContext _db;
    private readonly IZikClient _zik;
    private readonly TrendingItemStore _items;
    private readonly AgentTaskService _tasks;
    private readonly ResearchCatalog _catalog;
    private readonly IServiceScopeFactory _scopes;
    private readonly ZikPacer _pacer;
    private readonly ILogger<CatalogRunner> _logger;
    private readonly TimeProvider _time;

    public CatalogRunner(AppDbContext db, IZikClient zik, TrendingItemStore items, AgentTaskService tasks, ResearchCatalog catalog, IServiceScopeFactory scopes,
        ZikPacer pacer, ILogger<CatalogRunner> logger, TimeProvider time)
    {
        _db = db;
        _zik = zik;
        _items = items;
        _tasks = tasks;
        _catalog = catalog;
        _scopes = scopes;
        _pacer = pacer;
        _logger = logger;
        _time = time;
    }

    /// <summary>
    /// Một lượt: kiểm công tắc / nghỉ / nhường phiên / trần ngày, rồi chạy các luồng song song tới hạn giờ (mỗi luồng tối đa
    /// <paramref name="maxCallsPerLane"/> lệnh), cuối lượt ghi số lệnh đã dùng và tốc độ hiện tại. <paramref name="sequential"/> cho test (thứ tự cố định).
    /// </summary>
    public async Task<CatalogTickResult> RunAsync(int maxCallsPerLane, TimeSpan window, CancellationToken cancellationToken,
        IReadOnlyList<(CatalogLane Lane, int Slot)>? lanes = null, bool sequential = false)
    {
        var connection = await _db.GetZikConnectionAsync(cancellationToken);
        if (!_zik.IsConfigured) return CatalogTickResult.Stopped("not_configured");
        if (!connection.ResearchEnabled) return CatalogTickResult.Stopped("disabled");
        if (connection.LoginBlocked) return CatalogTickResult.Stopped("login_blocked");
        var started = _time.GetUtcNow();
        if (connection.CatalogPausedUntil > started) return CatalogTickResult.Stopped("paused");
        if (ZikYield.ActiveUntil(connection, started) is not null) return CatalogTickResult.Stopped("yielded");
        _pacer.Configure(connection.ZikRateMax, connection.ZikRatePerMinute);
        if (_pacer.CooldownUntil > started) return CatalogTickResult.Stopped("rate_limited");

        ResetDailyCounter(connection, started);
        var tick = new CatalogTick(connection.CatalogDailyCap - connection.CatalogCallsToday, started + window, maxCallsPerLane);
        if (connection.CatalogCallsToday >= connection.CatalogDailyCap) return CatalogTickResult.Stopped("daily_cap");

        var plan = lanes ?? AllLanes;
        var results = new List<CatalogTickResult>();
        if (sequential)
        {
            foreach (var (lane, slot) in plan) results.Add(await RunLaneInScopeAsync(lane, slot, tick, cancellationToken));
        }
        else
        {
            results.AddRange(await Task.WhenAll(plan.Select(l => RunLaneInScopeAsync(l.Lane, l.Slot, tick, cancellationToken))));
        }

        // Chỉ lượt ghi bộ đếm ngày (các luồng ghi các trường riêng của mình) → không đè nhau.
        connection.CatalogCallsToday += tick.Taken;
        if (tick.Taken > 0) connection.CatalogLastCallAt = _time.GetUtcNow();
        connection.ZikRatePerMinute = _pacer.Rate;
        await _db.SaveChangesAsync(cancellationToken);

        var total = results.Aggregate(new CatalogTickResult(0, 0, 0, 0, null), (sum, r) => sum.Add(r));
        var reasons = results.Select(r => r.StoppedBecause).ToList();
        var stopped = tick.StopReason
            ?? reasons.FirstOrDefault(r => r is not (null or "no_work" or "window" or "max_calls" or "daily_cap")) // lỗi của một luồng không bị che
            ?? (reasons.All(r => r == "no_work") ? "no_work" : reasons.FirstOrDefault(r => r is "max_calls" or "window" or "daily_cap"));
        return total with { StoppedBecause = stopped };
    }

    private async Task<CatalogTickResult> RunLaneInScopeAsync(CatalogLane lane, int slot, CatalogTick tick, CancellationToken cancellationToken)
    {
        await using var scope = _scopes.CreateAsyncScope();
        try
        {
            return await scope.ServiceProvider.GetRequiredService<CatalogRunner>().RunLaneAsync(lane, slot, tick, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Luồng kéo kho {Lane} lỗi", lane);
            return CatalogTickResult.Stopped("lane_error");
        }
    }

    /// <summary>Một luồng: lấy việc kế (bỏ qua sản phẩm luồng khác đã nhận), gọi ZIK, lưu; tới khi hết việc / hết giờ / tín hiệu dừng.</summary>
    public async Task<CatalogTickResult> RunLaneAsync(CatalogLane lane, int slot, CatalogTick tick, CancellationToken cancellationToken)
    {
        var connection = await _db.GetZikConnectionAsync(cancellationToken);
        int pages = 0, checks = 0, found = 0, saved = 0, calls = 0, errors = 0, refreshed = 0, walmartChecks = 0, walmartFound = 0;
        string? stopped;
        while (true)
        {
            if (tick.StopReason is { } reason)
            {
                stopped = reason;
                break;
            }

            if (calls >= tick.MaxCallsPerLane)
            {
                stopped = "max_calls";
                break;
            }

            var now = _time.GetUtcNow();
            if (now >= tick.Deadline)
            {
                stopped = "window";
                break;
            }

            TrendingItem? item = null;
            if (lane == CatalogLane.Explorer)
            {
                if (!ExplorerDue(connection, now))
                {
                    stopped = "no_work";
                    break;
                }
            }
            else
            {
                item = lane switch
                {
                    CatalogLane.Amazon => await ClaimNextAsync(AmazonQueue(connection, now, preferOthers: slot == 0), tick, cancellationToken),
                    CatalogLane.Walmart => await ClaimNextAsync(WalmartQueue(connection, now), tick, cancellationToken),
                    _ => await ClaimNextAsync(PriceQueue(now), tick, cancellationToken)
                };
                if (item is null)
                {
                    stopped = "no_work";
                    break;
                }
            }

            if (!tick.TryTake())
            {
                tick.Stop("daily_cap");
                stopped = "daily_cap";
                break;
            }

            calls++;
            try
            {
                switch (lane)
                {
                    case CatalogLane.Explorer:
                        saved += await ExplorerPageAsync(connection, now, cancellationToken);
                        pages++;
                        break;
                    case CatalogLane.Price:
                        if (await RefreshPriceAsync(item!, now, cancellationToken)) refreshed++;
                        break;
                    case CatalogLane.Walmart:
                        walmartChecks++;
                        if ((await SourceCheckAsync(item!, tick, now, cancellationToken)).Found) walmartFound++;
                        break;
                    default:
                        var check = await SourceCheckAsync(item!, tick, now, cancellationToken);
                        checks++;
                        if (check.AskedWalmart) walmartChecks++;
                        if (check.WalmartFound) walmartFound++;
                        else if (check.Found) found++;
                        break;
                }

                errors = 0;
                await _db.SaveChangesAsync(cancellationToken);
            }
            catch (ZikException ex) when (ex.IsSessionYield || ex.Code == "rate_limited")
            {
                // Nhường phiên cho trình duyệt / ZIK báo quá nhanh (bộ điều tốc đã tự giảm và nghỉ): không phải lỗi của sản phẩm — mọi luồng dừng.
                _logger.LogInformation("Kéo kho ZIK dừng: {Message}", ex.Message);
                await _db.SaveChangesAsync(cancellationToken);
                stopped = ex.IsSessionYield ? "yielded" : ex.Code;
                tick.Stop(stopped);
                break;
            }
            catch (ZikException ex) when (ex.Code is "http_error" or "bad_response")
            {
                // Lỗi của một trang / một sản phẩm: bỏ qua nó (trang lỗi 2 lần thì sang bước kế), đi tiếp.
                // Một luồng lỗi 3 lần liền mới coi là ZIK có vấn đề → kho nghỉ 30 phút (quét keyword vẫn chạy).
                _logger.LogWarning("ZIK không trả được {What} ({Code}): {Message}", lane == CatalogLane.Explorer ? "trang Explorer" : "hàng nguồn", ex.Code, ex.Message);
                stopped = null;
                if (lane == CatalogLane.Explorer)
                {
                    connection.ExplorerLastError = Shorten(ex.Message);
                    if (++connection.ExplorerPageFailures >= 2) NextCategory(connection, now);
                }
                else
                {
                    // Thử lại sau 1 ngày (hàng chờ tìm 14 ngày) / ở vòng giá kế tiếp (hàng đã có mã).
                    item!.SupplierCheckedAt = lane == CatalogLane.Price ? now : now - AmazonRecheckAfter + TimeSpan.FromDays(1);
                }

                if (++errors >= 3)
                {
                    // Một luồng lỗi liền (vd. chỉ lệnh Walmart hỏng) → dừng riêng luồng đó; từ hai luồng trở lên mới coi là ZIK có vấn đề → cả kho nghỉ.
                    stopped = ex.Code;
                    if (tick.LaneFailed() >= 2)
                    {
                        connection.CatalogPausedUntil = now + ResearchRunner.ErrorPause;
                        tick.Stop(ex.Code);
                    }
                }

                await _db.SaveChangesAsync(cancellationToken);
                if (stopped is not null) break;
            }
            catch (ZikException ex)
            {
                // Đăng nhập / cấu hình: không phải lỗi của trang hay sản phẩm — kho nghỉ 30 phút.
                _logger.LogWarning("Kéo kho ZIK tạm dừng 30 phút ({Code}): {Message}", ex.Code, ex.Message);
                connection.CatalogPausedUntil = _time.GetUtcNow() + ResearchRunner.ErrorPause;
                connection.ExplorerLastError = Shorten(ex.Message);
                await _db.SaveChangesAsync(cancellationToken);
                stopped = ex.Code;
                tick.Stop(ex.Code);
                break;
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(ex, "Kéo kho ZIK không lưu được dữ liệu ({Lane})", lane);
                _db.ChangeTracker.Clear();
                stopped = "db_error";
                break;
            }
        }

        return new CatalogTickResult(pages, checks, found, saved, stopped, refreshed, walmartChecks, walmartFound, calls);
    }

    public static bool SweepInProgress(ZikConnection c) =>
        c.ExplorerSweepStartedAt is { } started && (c.ExplorerSweepFinishedAt is not { } finished || finished < started);

    private static bool ExplorerDue(ZikConnection c, DateTimeOffset now) =>
        c.ExplorerEnabled && (SweepInProgress(c) || c.ExplorerSweepFinishedAt is not { } finished || now - finished >= SweepEvery);

    private async Task<int> ExplorerPageAsync(ZikConnection connection, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!SweepInProgress(connection))
        {
            // Đọc lượt trước khi đổi trạng thái vòng: lỗi ở đây thì vòng chưa bắt đầu, lượt sau làm lại từ đầu.
            var left = (await _zik.GetLimitsAsync("EbayPe", cancellationToken)).ScansLeft;
            connection.ExplorerSweepStartedAt = now;
            connection.ExplorerCategoryIndex = 0;
            connection.ExplorerPage = 1;
            connection.ExplorerPageFailures = 0;
            connection.ExplorerLastError = null;
            Baseline(connection, left, now);
        }
        else if (connection.ExplorerSearchesLeftAtStart is null || connection.SessionTakenAt > connection.ExplorerBaselineAt)
        {
            // Vừa nhường phiên cho trình duyệt (Minsu có thể tự bấm Search) → lấy lại mốc, không đổ cho máy chủ.
            Baseline(connection, (await _zik.GetLimitsAsync("EbayPe", cancellationToken)).ScansLeft, now);
        }

        var index = Math.Clamp(connection.ExplorerCategoryIndex, 0, SweepSteps(connection) - 1);
        var (category, walmart, min, max) = Step(connection, index);
        var page = Math.Clamp(connection.ExplorerPage, 1, MaxPagesPerCategory);
        var firstOfSweep = index == 0 && page == 1;
        var query = new ZikExplorerQuery(null, category, AmazonUsOnly: !walmart, min, max, connection.ResearchMinItemSales,
            ExcludeVero: true, ExcludeRisky: true, WalmartOnly: walmart);
        var listings = await _zik.ExploreProductsAsync(query, page, cancellationToken);

        var tally = new TrendingUpsertTally();
        var saved = await _items.UpsertAsync(listings.Select(TrendingMapper.FromExplorer).ToList(), now, tally, keywordScore: null, cancellationToken);
        _db.ResearchRuns.Add(new ResearchRun
        {
            Id = Guid.NewGuid(),
            Source = ResearchRunSource.ZikExplorer,
            RanAt = now,
            Day = DateOnly.FromDateTime(now.UtcDateTime),
            Sales = listings.Sum(l => l.Sales30d ?? 0),
            ListingsReturned = listings.Count,
            ListingsWithSales = listings.Count(l => l.Sales30d > 0),
            ItemsSaved = saved.Count,
            ItemsCreated = tally.Created,
            ReportedBy = TrendingMapper.Trim($"{StepLabel(connection, index)} · trang {page}", 100)
        });

        // Shop đang dropship từ Amazon / Walmart bán chạy → theo dõi bằng Competitor Research (kéo listing bán chạy 7/14/30 ngày của họ).
        if (await _catalog.CountSellersAddedTodayAsync(ResearchSellerSource.Explorer, now, cancellationToken) < ExplorerSellerDailyCap)
        {
            var sellers = listings.Where(l => l.Seller is not null && (l.Sales30d ?? 0) >= 20)
                .GroupBy(l => l.Seller!.Trim().ToLowerInvariant())
                .OrderByDescending(g => g.Sum(l => l.Sales30d ?? 0))
                .Take(ExplorerSellersPerPage)
                .Select(g => new SellerCandidate(g.Key, Detail: $"Dropship {(walmart ? "Walmart" : "Amazon")} · {category}", Priority: 3));
            await _catalog.AddSellersAsync(sellers, ResearchSellerSource.Explorer, new ResearchAddContext(now), cancellationToken);
        }

        connection.ExplorerPageFailures = 0;
        var stepDone = listings.Count < PageSize || page >= MaxPagesPerCategory;
        if (stepDone) NextCategory(connection, now);
        else connection.ExplorerPage = page + 1;

        // Kiểm lượt sau trang đầu của vòng và sau mỗi bước: ZIK mà trừ lượt thì dừng sớm, không ăn hết 100 lượt của Minsu.
        if (firstOfSweep || stepDone) await GuardSearchesAsync(connection, now, cancellationToken);
        return saved.Count;
    }

    private static void Baseline(ZikConnection connection, int searchesLeft, DateTimeOffset now)
    {
        connection.ExplorerSearchesLeftAtStart = searchesLeft;
        connection.ExplorerBaselineAt = now;
    }

    private static void NextCategory(ZikConnection connection, DateTimeOffset now)
    {
        connection.ExplorerCategoryIndex++;
        connection.ExplorerPage = 1;
        connection.ExplorerPageFailures = 0;
        if (connection.ExplorerCategoryIndex >= SweepSteps(connection))
        {
            connection.ExplorerCategoryIndex = 0;
            connection.ExplorerSweepFinishedAt = now;
        }
    }

    private async Task GuardSearchesAsync(ZikConnection connection, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (connection.ExplorerSearchesLeftAtStart is not { } before) return;
        var after = (await _zik.GetLimitsAsync("EbayPe", cancellationToken)).ScansLeft;
        if (after >= before)
        {
            Baseline(connection, after, now); // kỳ mới được cộng lượt → mốc mới
            return;
        }

        connection.ExplorerEnabled = false;
        connection.ExplorerLastError = $"ZIK trừ lượt Product Explorer trong lúc máy chủ quét ({before} → {after}) — đã tự tắt Explorer.";
        _logger.LogWarning("Lượt EbayPe giảm từ {Before} xuống {After} trong vòng Explorer — tắt Explorer.", before, after);
    }

    /// <summary>Lấy dòng đầu tiên chưa luồng nào nhận (hai luồng Amazon chạy cùng lúc không tìm trùng một sản phẩm).</summary>
    private static async Task<TrendingItem?> ClaimNextAsync(IQueryable<TrendingItem> ordered, CatalogTick tick, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var claimed = tick.Claimed();
            var rows = await ordered.Where(i => !claimed.Contains(i.Id)).Take(3).ToListAsync(cancellationToken);
            if (rows.Count == 0) return null;
            if (rows.FirstOrDefault(r => tick.Claim(r.Id)) is { } row) return row;
        }

        return null;
    }

    /// <summary>Hàng chờ tìm Amazon (rồi Walmart nếu Amazon không có): luồng 1 ưu tiên sản phẩm không đến từ Explorer (keyword, shop, Terapeak…).</summary>
    private IQueryable<TrendingItem> AmazonQueue(ZikConnection connection, DateTimeOffset now, bool preferOthers)
    {
        var queue = SourceQueue(_db.TrendingItems, connection, now - AmazonRecheckAfter).Where(i => i.Supplier != TrendingSupplier.Walmart);
        return preferOthers
            ? queue.OrderBy(i => i.Origin == TrendingOrigin.ZikExplorer).ThenByDescending(i => i.Score ?? 0).ThenByDescending(i => i.Supplier == TrendingSupplier.AmazonUS)
                .ThenByDescending(i => i.Sales ?? 0).ThenBy(i => i.Id)
            : Ordered(queue);
    }

    /// <summary>Listing ZIK báo dropship từ Walmart: hỏi thẳng Walmart (hàng chờ riêng — không bị xếp sau hàng nghìn dòng Amazon).</summary>
    private IQueryable<TrendingItem> WalmartQueue(ZikConnection connection, DateTimeOffset now) =>
        Ordered(SourceQueue(_db.TrendingItems, connection, now - AmazonRecheckAfter).Where(i => i.Supplier == TrendingSupplier.Walmart));

    private IQueryable<TrendingItem> PriceQueue(DateTimeOffset now) =>
        PriceRefreshQueue(_db.TrendingItems, now - PriceRefreshEvery)
            .OrderByDescending(i => i.Status == TrendingStatus.Shortlisted)
            .ThenByDescending(i => i.Score ?? 0)
            .ThenBy(i => i.Id);

    // Điểm trước (null coi như 0 — Postgres xếp NULL lên đầu khi DESC); cùng điểm thì dòng ZIK đã biết dropship Amazon trước.
    private static IQueryable<TrendingItem> Ordered(IQueryable<TrendingItem> queue) => queue
        .OrderByDescending(i => i.Score ?? 0)
        .ThenByDescending(i => i.Supplier == TrendingSupplier.AmazonUS)
        .ThenByDescending(i => i.Sales ?? 0)
        .ThenBy(i => i.Id);

    /// <summary>Sản phẩm chờ tìm nguồn (Amazon rồi Walmart): chưa có mã nguồn, chưa xử lý, giá trong khoảng cài đặt, chưa tìm trong 14 ngày.</summary>
    public static IQueryable<TrendingItem> SourceQueue(IQueryable<TrendingItem> items, ZikConnection connection, DateTimeOffset recheckBefore) =>
        items.Where(i => i.SupplierItemId == null
            && (i.Supplier == TrendingSupplier.Unknown || i.Supplier == TrendingSupplier.AmazonUS || i.Supplier == TrendingSupplier.Walmart)
            && (i.Status == TrendingStatus.New || i.Status == TrendingStatus.Shortlisted)
            && (i.SupplierCheckedAt == null || i.SupplierCheckedAt < recheckBefore)
            && i.EbayPrice != null && i.EbayPrice >= connection.ResearchMinPrice && i.EbayPrice <= connection.ResearchMaxPrice);

    /// <summary>Hàng đã có mã Amazon / Walmart cần cập nhật giá / còn hàng (mỗi ~ngày): "Đã chọn" trước, rồi điểm cao.</summary>
    public static IQueryable<TrendingItem> PriceRefreshQueue(IQueryable<TrendingItem> items, DateTimeOffset staleBefore) =>
        items.Where(i => (i.Supplier == TrendingSupplier.AmazonUS || i.Supplier == TrendingSupplier.Walmart) && i.SupplierItemId != null && i.EbayPrice != null && i.EbayPrice > 0
            && (i.Status == TrendingStatus.New || i.Status == TrendingStatus.Shortlisted)
            && (i.SupplierCheckedAt == null || i.SupplierCheckedAt < staleBefore));

    private async Task<bool> RefreshPriceAsync(TrendingItem item, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var match = item.Supplier == TrendingSupplier.Walmart
            ? await _zik.FindWalmartMatchAsync(item.EbayItemId, cancellationToken)
            : await _zik.FindAmazonMatchAsync(item.EbayItemId, item.EbayPrice!.Value, cancellationToken);
        if (match is null)
        {
            item.SupplierCheckedAt = now; // ZIK không trả hàng hôm nay — giữ giá cũ kèm mốc cũ, mai thử lại
            return false;
        }

        return await SupplierMatch.RefreshSupplierAsync(_db, item, Found(match), now, cancellationToken);
    }

    private static AmazonFound Found(ZikAmazonMatch match) =>
        new(match.Asin, match.Title, match.Price, match.ImageUrl, match.Rating, match.Reviews, match.Prime, match.OutOfStock is { } oos ? !oos : null);

    private record SourceCheck(bool Found, bool AskedWalmart, bool WalmartFound);

    /// <summary>Tìm nguồn: Amazon trước (Minsu bán từ Amazon là chính); không có thì Walmart. Listing ZIK báo dropship Walmart thì tìm Walmart luôn.</summary>
    private async Task<SourceCheck> SourceCheckAsync(TrendingItem item, CatalogTick tick, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var applied = false;
        var askedWalmart = false;
        var walmartFound = false;
        var walmartRow = item.Supplier == TrendingSupplier.Walmart;
        if (!walmartRow)
        {
            var amazon = await _zik.FindAmazonMatchAsync(item.EbayItemId, item.EbayPrice!.Value, cancellationToken);
            item.SupplierCheckedAt = now; // chỉ ghi sau khi ZIK trả lời — lỗi mạng thì thử lại sớm
            applied = amazon is not null && await SupplierMatch.ApplyAmazonAsync(_db, item, Found(amazon), FoundBy, now, cancellationToken);
        }

        if (!applied)
        {
            if (!walmartRow) tick.TakeExtra(); // lệnh thứ hai trong lượt
            askedWalmart = !walmartRow;
            ZikAmazonMatch? walmart = null;
            try
            {
                walmart = await _zik.FindWalmartMatchAsync(item.EbayItemId, cancellationToken);
            }
            catch (ZikException ex) when (!walmartRow && !ex.IsSessionYield && ex.Code is "http_error" or "bad_response")
            {
                // Lệnh Walmart dự phòng lỗi: coi như không thấy — không làm hỏng kết quả Amazon, không làm kho nghỉ.
                _logger.LogWarning("ZIK tìm hàng Walmart lỗi ({Code}): {Message}", ex.Code, ex.Message);
            }

            item.SupplierCheckedAt = now;
            applied = walmart is not null && await SupplierMatch.ApplyWalmartAsync(_db, item, Found(walmart), FoundBy, now, cancellationToken);
            walmartFound = applied && askedWalmart;
        }

        if (applied)
        {
            // Việc tìm nguồn đang chờ agent cho sản phẩm này không cần nữa.
            var open = await _db.AgentTasks
                .Where(t => t.Type == AgentTaskType.AmazonMatch && t.TrendingItemId == item.Id && (t.Status == AgentTaskStatus.Queued || t.Status == AgentTaskStatus.Leased))
                .ToListAsync(cancellationToken);
            foreach (var task in open)
            {
                task.Status = AgentTaskStatus.Done;
                task.CompletedAt = now;
                task.CompletedBy = FoundBy;
                task.LeaseUntil = null;
                task.Version = Guid.NewGuid();
            }

            // Hàng anh đã "Chọn" mà giờ mới có nguồn: Amazon → việc cho extension nhập vào Kho nguồn; Walmart → máy chủ tự nhập bằng dữ liệu ZIK.
            if (item.Status == TrendingStatus.Shortlisted) await _tasks.EnsureImportTaskAsync(item, item.StatusChangedByUserId, cancellationToken);
            return new SourceCheck(true, askedWalmart, walmartFound);
        }

        // ZIK không thấy: điểm giảm (khó dropship); sản phẩm vẫn điểm cao thì giao agent tìm tay (không trùng việc đang mở).
        await SupplierMatch.RescoreAsync(_db, item, cancellationToken);
        if (item.Score >= ResearchScoring.HotFrom && item.Status is TrendingStatus.New or TrendingStatus.Shortlisted)
        {
            await _tasks.EnsureAmazonMatchTaskAsync(item, item.Score ?? 0, null, cancellationToken);
        }

        return new SourceCheck(false, askedWalmart, false);
    }

    private static void ResetDailyCounter(ZikConnection connection, DateTimeOffset now)
    {
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        if (connection.CatalogCallsDate == today) return;
        connection.CatalogCallsDate = today;
        connection.CatalogCallsToday = 0;
    }

    private static string Shorten(string message) => message.Length <= 500 ? message : message[..500];
}

/// <summary>
/// Hangfire "trending-catalog-tick" (mỗi phút): nhập thẳng sản phẩm Walmart "Đã chọn" bằng dữ liệu ZIK, rồi một lượt kéo kho
/// (các luồng song song trong ~50 giây, nhịp do bộ điều tốc ZIK chung).
/// </summary>
public class CatalogTickJob
{
    private readonly CatalogRunner _runner;
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<CatalogTickJob> _logger;

    public CatalogTickJob(CatalogRunner runner, IServiceScopeFactory scopes, ILogger<CatalogTickJob> logger)
    {
        _runner = runner;
        _scopes = scopes;
        _logger = logger;
    }

    [AutomaticRetry(Attempts = 0)]
    [DisableConcurrentExecution(120)]
    public Task Execute() => Execute(CancellationToken.None); // job xếp hàng trước bản 2026-10-11 (không có token)

    /// <summary>
    /// Hangfire truyền token tắt máy: deploy dừng tiến trình → lượt dừng ngay (lệnh ZIK đang chờ / đang gửi bị hủy) và trả khóa
    /// DisableConcurrentExecution; không thì khóa của tiến trình cũ treo ~10 phút, mọi lượt sau deploy đều chờ khóa rồi lỗi.
    /// </summary>
    [AutomaticRetry(Attempts = 0)]
    [DisableConcurrentExecution(120)]
    public async Task Execute(CancellationToken cancellationToken)
    {
        try
        {
            // Scope riêng: lần nhập lỗi không để lại thay đổi dở trong DbContext của lượt kéo kho.
            await using var scope = _scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<WalmartZikImporter>().RunAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không nhập được sản phẩm Walmart đã chọn");
        }

        // 40 giây: lệnh cuối của mỗi luồng còn phải chờ lượt ở bộ điều tốc chung (vài luồng × nhịp) + thời gian ZIK trả lời → lượt xong trong ~1 phút,
        // không dồn sang lượt sau (đo 2026-10-11: cửa sổ 50 giây → lượt ~70 giây, cứ ~7 phút một lượt chờ khóa quá 120 giây và bị bỏ).
        await _runner.RunAsync(maxCallsPerLane: 1000, window: TimeSpan.FromSeconds(40), cancellationToken);
    }
}

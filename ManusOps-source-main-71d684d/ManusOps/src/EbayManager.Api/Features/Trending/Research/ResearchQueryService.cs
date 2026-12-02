using System.Globalization;
using System.Text.Json;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Integrations.Zik;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Trending.Research;

/// <summary>Trang "Nên bán ngay" + tab Keyword / Seller: xếp hạng, thống kê, thêm / tạm dừng / quét ngay, cài đặt nhịp quét.</summary>
public class ResearchQueryService
{
    public const int MaxLinesPerAdd = 500;
    private static readonly TimeSpan RankingWindow = TimeSpan.FromDays(30);
    private readonly AppDbContext _db;
    private readonly IZikClient _zik;
    private readonly ResearchCatalog _catalog;
    private readonly AgentTaskService _tasks;
    private readonly ZikPacer _pacer;
    private readonly TimeProvider _time;

    public ResearchQueryService(AppDbContext db, IZikClient zik, ResearchCatalog catalog, AgentTaskService tasks, ZikPacer pacer, TimeProvider time)
    {
        _db = db;
        _zik = zik;
        _catalog = catalog;
        _tasks = tasks;
        _pacer = pacer;
        _time = time;
    }

    public async Task<ResearchOverviewDto> OverviewAsync(User actor, CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow();
        var since = now - RankingWindow;
        var weekAgo = now.AddDays(-7);
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var connection = await _db.GetZikConnectionAsync(cancellationToken);
        var keywords = _db.ResearchKeywords.AsNoTracking();
        var active = keywords.Where(k => k.Status == ResearchStatus.Active);
        var items = _db.TrendingItems.AsNoTracking();

        var engine = new ResearchEngineDto(
            _zik.IsConfigured,
            connection.ResearchEnabled,
            connection.ResearchIntervalSeconds,
            connection.ResearchDailyCap,
            connection.ResearchCallsDate == DateOnly.FromDateTime(now.UtcDateTime) ? connection.ResearchCallsToday : 0,
            connection.ResearchLastCallAt,
            connection.ResearchPausedUntil > now ? connection.ResearchPausedUntil : null,
            ZikYield.ActiveUntil(connection, now),
            connection.ResearchLastError,
            connection.ResearchSourcesRefreshedAt,
            connection.CatalogHarvestedAt,
            await active.CountAsync(k => k.NextRunAt <= now, cancellationToken),
            await _db.ResearchSellers.CountAsync(s => s.Status == ResearchStatus.Active && s.NextRunAt <= now, cancellationToken));

        var kpis = new ResearchKpisDto(
            await active.CountAsync(cancellationToken),
            await active.CountAsync(k => k.Heat == ResearchHeat.Hot, cancellationToken),
            await active.CountAsync(k => k.Heat == ResearchHeat.Hot && k.HotSince >= weekAgo, cancellationToken),
            await _db.ResearchRuns.CountAsync(r => r.Day == today && (r.Source == ResearchRunSource.ZikKeyword || r.Source == ResearchRunSource.ZikSeller), cancellationToken),
            await items.CountAsync(cancellationToken),
            await items.CountAsync(i => i.FirstSeenAt >= weekAgo, cancellationToken),
            await _db.ResearchSellers.CountAsync(s => s.Status == ResearchStatus.Active, cancellationToken),
            await _db.ResearchRuns.CountAsync(r => r.Day == today && r.Source == ResearchRunSource.Terapeak, cancellationToken),
            await _db.AgentTasks.CountAsync(t => t.Status == AgentTaskStatus.Queued || t.Status == AgentTaskStatus.Leased, cancellationToken),
            await items.CountAsync(i => i.Status == TrendingStatus.Proposed, cancellationToken)
                + await keywords.CountAsync(k => k.Status == ResearchStatus.Proposed, cancellationToken));

        var topKeywords = await active
            .Where(k => k.Score != null && k.LastRunAt >= since)
            .OrderByDescending(k => k.Score).ThenByDescending(k => k.TerapeakSold ?? k.ZikSales).ThenBy(k => k.Id)
            .Take(15).ToListAsync(cancellationToken);

        var openStatuses = new[] { TrendingStatus.New, TrendingStatus.Shortlisted };
        var topProducts = await items
            .Where(i => openStatuses.Contains(i.Status) && i.Score != null && i.LastSeenAt >= since)
            // Bán được ngay trước: đã có hàng Amazon còn hàng, rồi mới tới sản phẩm còn chờ tìm nguồn.
            .OrderByDescending(i => i.SupplierItemId != null && i.SupplierInStock != false)
            .ThenByDescending(i => i.Score).ThenByDescending(i => i.Sales).ThenBy(i => i.Id)
            .Take(15).ToListAsync(cancellationToken);

        var risingKeywords = (await active
                .Where(k => k.LastRunAt >= since
                    && ((k.ZikPreviousSales >= 50 && k.ZikSales * 10 >= k.ZikPreviousSales * 13)
                        || (k.TerapeakPreviousSold >= 100 && k.TerapeakSold * 10 >= k.TerapeakPreviousSold * 13)))
                .ToListAsync(cancellationToken))
            .OrderByDescending(Growth).ThenByDescending(k => k.Score)
            .Take(10).ToList();

        var risingProducts = await items
            .Where(i => openStatuses.Contains(i.Status) && i.LastSeenAt >= since)
            .Where(TrendingQueryService.RisingExpression)
            .OrderByDescending(i => i.Score).ThenBy(i => i.Id)
            .Take(10).ToListAsync(cancellationToken);

        var events = await EventsAsync(now, cancellationToken);

        var topSellers = await _db.ResearchSellers.AsNoTracking()
            .Where(s => s.Status == ResearchStatus.Active && s.Score != null)
            .OrderByDescending(s => s.Score).ThenByDescending(s => s.QuantitySold).ThenBy(s => s.Id)
            .Take(8).ToListAsync(cancellationToken);
        var sellerItemCounts = await SellerItemCountsAsync(topSellers.Select(s => s.SellerName).ToList(), cancellationToken);

        // Biểu đồ 30 ngày: lượt quét + sản phẩm mới đếm thẳng từ lịch sử (cột Day có chỉ mục); số keyword nóng từ ảnh chụp ngày.
        var firstDay = today.AddDays(-29);
        var runCounts = await _db.ResearchRuns.AsNoTracking().Where(r => r.Day >= firstDay)
            .GroupBy(r => new { r.Day, r.Source })
            .Select(g => new { g.Key.Day, g.Key.Source, Count = g.Count(), Created = g.Sum(r => r.ItemsCreated) })
            .ToListAsync(cancellationToken);
        var hotByDay = await _db.ResearchDailyStats.AsNoTracking().Where(d => d.Day >= firstDay).ToDictionaryAsync(d => d.Day, d => d.HotKeywords, cancellationToken);
        var days = Enumerable.Range(0, 30).Select(offset =>
        {
            var day = firstDay.AddDays(offset);
            int Runs(ResearchRunSource source) => runCounts.Where(r => r.Day == day && r.Source == source).Sum(r => r.Count);
            return new ResearchDayDto(day, Runs(ResearchRunSource.ZikKeyword), Runs(ResearchRunSource.ZikSeller), Runs(ResearchRunSource.Terapeak),
                runCounts.Where(r => r.Day == day).Sum(r => r.Created), hotByDay.GetValueOrDefault(day));
        }).ToList();

        var scanNames = await ScanNamesAsync(topProducts.Concat(risingProducts), cancellationToken);
        var dayStart = new DateTimeOffset(today.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var explorerRuns = _db.ResearchRuns.Where(r => r.Day == today && r.Source == ResearchRunSource.ZikExplorer);
        var checkedToday = items.Where(i => i.SupplierCheckedAt >= dayStart);
        var sweepRunning = CatalogRunner.SweepInProgress(connection);
        var sourceQueue = CatalogRunner.SourceQueue(items, connection, now - CatalogRunner.AmazonRecheckAfter);
        var catalog = new ResearchCatalogDto(
            connection.ExplorerEnabled,
            connection.ExplorerLastError,
            sweepRunning,
            connection.ExplorerSweepFinishedAt,
            sweepRunning ? connection.ExplorerCategoryIndex : 0,
            CatalogRunner.SweepSteps(connection),
            sweepRunning ? CatalogRunner.StepLabel(connection, connection.ExplorerCategoryIndex) : null,
            connection.CatalogCallsDate == today ? connection.CatalogCallsToday : 0,
            await explorerRuns.CountAsync(cancellationToken),
            await explorerRuns.SumAsync(r => r.ItemsCreated, cancellationToken),
            await checkedToday.CountAsync(cancellationToken),
            await checkedToday.CountAsync(i => i.SupplierFoundBy == CatalogRunner.FoundBy && i.SupplierItemId != null && i.Supplier != TrendingSupplier.Walmart, cancellationToken),
            await sourceQueue.CountAsync(i => i.Supplier != TrendingSupplier.Walmart, cancellationToken),
            await items.CountAsync(i => i.SupplierItemId != null && i.SupplierPriceAt >= dayStart, cancellationToken),
            await CatalogRunner.PriceRefreshQueue(items, now - CatalogRunner.PriceRefreshEvery).CountAsync(cancellationToken),
            connection.CatalogDailyCap,
            _pacer.Rate,
            _pacer.MaxRate,
            _pacer.CooldownUntil > now ? _pacer.CooldownUntil : null,
            await checkedToday.CountAsync(i => i.SupplierFoundBy == CatalogRunner.FoundBy && i.SupplierItemId != null && i.Supplier == TrendingSupplier.Walmart, cancellationToken),
            await sourceQueue.CountAsync(i => i.Supplier == TrendingSupplier.Walmart, cancellationToken));

        return new ResearchOverviewDto(
            engine,
            catalog,
            kpis,
            topKeywords.Select(k => ToDto(k)).ToList(),
            topProducts.Select(i => TrendingQueryService.ToDto(i, ScanName(scanNames, i))).ToList(),
            risingKeywords.Select(k => ToDto(k)).ToList(),
            risingProducts.Select(i => TrendingQueryService.ToDto(i, ScanName(scanNames, i))).ToList(),
            events,
            topSellers.Select(s => ToDto(s, sellerItemCounts.GetValueOrDefault(s.SellerName))).ToList(),
            days,
            TrendingQueryService.CanReview(actor),
            actor.Role is UserRole.SystemAdmin or UserRole.TeamAdmin);
    }

    public async Task<ResearchKeywordPageDto> ListKeywordsAsync(ResearchKeywordQuery query, CancellationToken cancellationToken)
    {
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 10, 200);
        var now = _time.GetUtcNow();
        var filtered = _db.ResearchKeywords.AsNoTracking();
        if (TryParse<ResearchKeywordSource>(query.Source, out var source)) filtered = filtered.Where(k => k.Source == source);
        var search = KeywordText.Normalize(query.Search);
        if (search is not null) filtered = filtered.Where(k => k.Keyword.Contains(search));
        if (query.MinScore is { } minScore) filtered = filtered.Where(k => k.Score >= minScore);
        if (query.Rising == true)
        {
            filtered = filtered.Where(k => (k.ZikPreviousSales >= 50 && k.ZikSales * 10 >= k.ZikPreviousSales * 13)
                || (k.TerapeakPreviousSold >= 100 && k.TerapeakSold * 10 >= k.TerapeakPreviousSold * 13));
        }

        var byGroup = await filtered.GroupBy(k => new { k.Status, k.Heat }).Select(g => new { g.Key.Status, g.Key.Heat, Count = g.Count() }).ToListAsync(cancellationToken);
        int Active(ResearchHeat heat) => byGroup.Where(x => x.Status == ResearchStatus.Active && x.Heat == heat).Sum(x => x.Count);
        int Status(ResearchStatus status) => byGroup.Where(x => x.Status == status).Sum(x => x.Count);
        var counts = new ResearchKeywordCountsDto(Active(ResearchHeat.Hot), Active(ResearchHeat.Warm), Active(ResearchHeat.Cold), Active(ResearchHeat.New),
            Status(ResearchStatus.Paused), Status(ResearchStatus.Rejected), Status(ResearchStatus.Proposed));

        if (TryParse<ResearchStatus>(query.Status, out var status)) filtered = filtered.Where(k => k.Status == status);
        if (TryParse<ResearchHeat>(query.Heat, out var heat)) filtered = filtered.Where(k => k.Heat == heat && k.Status == ResearchStatus.Active);
        var total = await filtered.CountAsync(cancellationToken);
        var rows = await SortKeywords(filtered, query.Sort, query.Dir).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        return new ResearchKeywordPageDto(rows.Select(k => ToDto(k)).ToList(), total, page, pageSize, counts);
    }

    public async Task<ResearchKeywordDetailDto> KeywordDetailAsync(Guid id, CancellationToken cancellationToken)
    {
        var keyword = await _db.ResearchKeywords.AsNoTracking().FirstOrDefaultAsync(k => k.Id == id, cancellationToken)
            ?? throw new AppException(404, "Không tìm thấy keyword.", "not_found");
        var runs = await _db.ResearchRuns.AsNoTracking().Where(r => r.KeywordId == id).OrderByDescending(r => r.RanAt).Take(60).ToListAsync(cancellationToken);
        var items = await _db.TrendingItems.AsNoTracking().Where(i => i.ResearchKeywordId == id)
            .OrderBy(i => i.Score == null).ThenByDescending(i => i.Score).ThenBy(i => i.Id).Take(20).ToListAsync(cancellationToken);
        var openTask = await _db.AgentTasks.AsNoTracking()
            .Where(t => t.KeywordId == id && t.Type == AgentTaskType.Terapeak && (t.Status == AgentTaskStatus.Queued || t.Status == AgentTaskStatus.Leased))
            .Select(t => t.Status.ToString()).FirstOrDefaultAsync(cancellationToken);
        return new ResearchKeywordDetailDto(
            ToDto(keyword),
            runs.Select(r => new ResearchRunDto(r.RanAt, r.Source.ToString(), r.Sales, r.ListingsWithSales, r.ListingsReturned, r.TotalListings,
                r.Sellers, r.AveragePrice, r.SellThroughPercent, r.Revenue, r.Score, r.ItemsSaved, r.ReportedBy)).ToList(),
            items.Select(i => TrendingQueryService.ToDto(i, null)).ToList(),
            openTask);
    }

    public async Task<ResearchAddResult> AddKeywordsAsync(User actor, AddResearchTextRequest request, CancellationToken cancellationToken)
    {
        var lines = SplitLines(request.Text);
        var result = await _catalog.AddKeywordsAsync(
            lines.Select(l => new KeywordCandidate(l, Detail: actor.DisplayName, Reason: request.Reason, Priority: 8)),
            ResearchKeywordSource.Manual, new ResearchAddContext(_time.GetUtcNow(), UserId: actor.Id), cancellationToken);
        Audit(actor, "research.keywords_add", new { added = result.Added, existing = result.Existing, invalid = result.Invalid });
        await _db.SaveChangesAsync(cancellationToken);
        return result;
    }

    public async Task<ResearchAddResult> AddSellersAsync(User actor, AddResearchTextRequest request, CancellationToken cancellationToken)
    {
        var lines = SplitLines(request.Text);
        var result = await _catalog.AddSellersAsync(
            lines.Select(l => new SellerCandidate(l, Detail: actor.DisplayName, Reason: request.Reason, Priority: 8)),
            ResearchSellerSource.Manual, new ResearchAddContext(_time.GetUtcNow(), UserId: actor.Id), cancellationToken);
        Audit(actor, "research.sellers_add", new { added = result.Added, existing = result.Existing, invalid = result.Invalid });
        await _db.SaveChangesAsync(cancellationToken);
        return result;
    }

    /// <summary>Tạm dừng / Bỏ / Bật lại / Duyệt keyword. Duyệt keyword agent (Proposed → Active) cần quyền duyệt.</summary>
    public async Task<ReviewResult> SetKeywordStatusAsync(User actor, ResearchStatusRequest request, CancellationToken cancellationToken)
    {
        var (ids, next) = ParseStatusRequest(request);
        var rows = await _db.ResearchKeywords.Where(k => ids.Contains(k.Id)).ToListAsync(cancellationToken);
        var now = _time.GetUtcNow();
        foreach (var row in rows)
        {
            if (row.Status == ResearchStatus.Proposed)
            {
                row.ReviewedAt = now;
                row.ReviewedByUserId = actor.Id;
            }

            if (next == ResearchStatus.Active && row.Status != ResearchStatus.Active) row.NextRunAt = now;
            row.Status = next;
        }

        Audit(actor, "research.keywords_status", new { status = next.ToString(), count = rows.Count });
        await _db.SaveChangesAsync(cancellationToken);
        return new ReviewResult(rows.Count, ids.Count - rows.Count);
    }

    public async Task<ReviewResult> SetSellerStatusAsync(User actor, ResearchStatusRequest request, CancellationToken cancellationToken)
    {
        var (ids, next) = ParseStatusRequest(request);
        var rows = await _db.ResearchSellers.Where(s => ids.Contains(s.Id)).ToListAsync(cancellationToken);
        var now = _time.GetUtcNow();
        foreach (var row in rows)
        {
            if (next == ResearchStatus.Active && row.Status != ResearchStatus.Active) row.NextRunAt = now;
            row.Status = next;
        }

        Audit(actor, "research.sellers_status", new { status = next.ToString(), count = rows.Count });
        await _db.SaveChangesAsync(cancellationToken);
        return new ReviewResult(rows.Count, ids.Count - rows.Count);
    }

    /// <summary>"Quét ngay": đưa lên đầu hàng ZIK; kèm Terapeak thì tạo việc cho agent.</summary>
    public async Task<bool> RunKeywordNowAsync(User actor, Guid id, bool terapeak, CancellationToken cancellationToken)
    {
        var keyword = await _db.ResearchKeywords.FirstOrDefaultAsync(k => k.Id == id, cancellationToken)
            ?? throw new AppException(404, "Không tìm thấy keyword.", "not_found");
        if (keyword.Status is ResearchStatus.Rejected or ResearchStatus.Proposed
            || (keyword.Status == ResearchStatus.Paused && !TrendingQueryService.CanReview(actor)))
        {
            throw new AppException(409, "Keyword đang tạm dừng, bị bỏ hoặc chờ duyệt — người duyệt bật lại trước khi quét.", "keyword_inactive");
        }

        var now = _time.GetUtcNow();
        keyword.Status = ResearchStatus.Active;
        keyword.NextRunAt = now;
        keyword.Priority = 100;
        var queued = terapeak && await _tasks.EnsureTerapeakTaskAsync(keyword, 50, actor.Id, cancellationToken) is not null;
        Audit(actor, "research.keyword_run", new { keyword = keyword.Keyword, terapeak });
        await _db.SaveChangesAsync(cancellationToken);
        return queued;
    }

    public async Task RunSellerNowAsync(User actor, Guid id, CancellationToken cancellationToken)
    {
        var seller = await _db.ResearchSellers.FirstOrDefaultAsync(s => s.Id == id, cancellationToken)
            ?? throw new AppException(404, "Không tìm thấy seller.", "not_found");
        if (seller.Status != ResearchStatus.Active && !TrendingQueryService.CanReview(actor))
        {
            throw new AppException(409, "Seller đang tạm dừng hoặc bị bỏ — người duyệt bật lại trước khi quét.", "seller_inactive");
        }

        seller.Status = ResearchStatus.Active;
        seller.NextRunAt = _time.GetUtcNow();
        seller.Priority = 100;
        Audit(actor, "research.seller_run", new { seller = seller.SellerName });
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<ResearchSellerPageDto> ListSellersAsync(string? status, string? search, string? sort, string? dir, int page, int pageSize, CancellationToken cancellationToken)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 10, 200);
        var filtered = _db.ResearchSellers.AsNoTracking();
        if (TryParse<ResearchStatus>(status, out var parsed)) filtered = filtered.Where(s => s.Status == parsed);
        var term = search?.Trim().ToLowerInvariant();
        if (!string.IsNullOrEmpty(term)) filtered = filtered.Where(s => s.SellerName.Contains(term));
        var total = await filtered.CountAsync(cancellationToken);
        var asc = string.Equals(dir, "asc", StringComparison.OrdinalIgnoreCase);
        IOrderedQueryable<ResearchSeller> ordered = (sort ?? "score").ToLowerInvariant() switch
        {
            "sold" => asc ? filtered.OrderBy(s => s.QuantitySold == null).ThenBy(s => s.QuantitySold) : filtered.OrderBy(s => s.QuantitySold == null).ThenByDescending(s => s.QuantitySold),
            "sellthrough" => asc ? filtered.OrderBy(s => s.SellThroughPercent == null).ThenBy(s => s.SellThroughPercent) : filtered.OrderBy(s => s.SellThroughPercent == null).ThenByDescending(s => s.SellThroughPercent),
            "lastrun" => asc ? filtered.OrderBy(s => s.LastRunAt == null).ThenBy(s => s.LastRunAt) : filtered.OrderBy(s => s.LastRunAt == null).ThenByDescending(s => s.LastRunAt),
            "name" => asc ? filtered.OrderBy(s => s.SellerName) : filtered.OrderByDescending(s => s.SellerName),
            _ => asc ? filtered.OrderBy(s => s.Score == null).ThenBy(s => s.Score) : filtered.OrderBy(s => s.Score == null).ThenByDescending(s => s.Score)
        };
        var rows = await ordered.ThenBy(s => s.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        var counts = await SellerItemCountsAsync(rows.Select(s => s.SellerName).ToList(), cancellationToken);
        return new ResearchSellerPageDto(rows.Select(s => ToDto(s, counts.GetValueOrDefault(s.SellerName))).ToList(), total, page, pageSize);
    }

    public async Task<ResearchSettingsDto> GetSettingsAsync(CancellationToken cancellationToken) => ToSettings(await _db.GetZikConnectionAsync(cancellationToken));

    public async Task<ResearchSettingsDto> UpdateSettingsAsync(User actor, ResearchSettingsDto request, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        if (request.IntervalSeconds is < 5 or > 120) errors["intervalSeconds"] = ["Nhịp gọi ZIK từ 5 đến 120 giây."];
        if (request.DailyCap is < 100 or > 10_000) errors["dailyCap"] = ["Trần mỗi ngày từ 100 đến 10.000 lệnh."];
        if (request.CatalogDailyCap is < 1_000 or > 100_000) errors["catalogDailyCap"] = ["Trần kéo kho mỗi ngày từ 1.000 đến 100.000 lệnh."];
        if (request.ZikRateMax is < 10 or > 60) errors["zikRateMax"] = ["Tốc độ ZIK tối đa từ 10 đến 60 lệnh/phút."];
        if (request.MinItemSales is < 1 or > 10_000) errors["minItemSales"] = ["Số bán tối thiểu để lưu sản phẩm từ 1 đến 10.000."];
        if (request.MinPrice < 0 || request.MaxPrice <= request.MinPrice || request.MaxPrice > 10_000) errors["price"] = ["Giá đến phải lớn hơn giá từ, tối đa $10.000."];
        if (errors.Count > 0) throw new AppException(400, "Cài đặt nghiên cứu không hợp lệ.", "validation_error", errors);

        var connection = await _db.GetZikConnectionAsync(cancellationToken);
        connection.ResearchEnabled = request.Enabled;
        connection.ResearchIntervalSeconds = request.IntervalSeconds;
        connection.ResearchDailyCap = request.DailyCap;
        connection.ResearchMinItemSales = request.MinItemSales;
        connection.ResearchMinPrice = request.MinPrice;
        connection.ResearchMaxPrice = request.MaxPrice;
        connection.AgentKeywordsNeedReview = request.AgentKeywordsNeedReview;
        if (request.ExplorerEnabled && !connection.ExplorerEnabled) connection.ExplorerLastError = null;
        connection.ExplorerEnabled = request.ExplorerEnabled;
        connection.CatalogDailyCap = request.CatalogDailyCap;
        connection.ZikRateMax = request.ZikRateMax;
        _pacer.Configure(request.ZikRateMax, connection.ZikRatePerMinute);
        if (request.Enabled) connection.ResearchPausedUntil = null; // bật lại = thử ngay, không chờ hết 30 phút tạm dừng
        connection.UpdatedAt = _time.GetUtcNow();
        Audit(actor, "research.settings", request);
        await _db.SaveChangesAsync(cancellationToken);
        return ToSettings(connection);
    }

    public static ResearchKeywordDto ToDto(ResearchKeyword k) => new(
        k.Id, k.Keyword, k.Source.ToString(), k.SourceDetail, k.Reason, k.Status.ToString(), k.Priority, k.NextRunAt, k.LastRunAt, k.RunCount, k.LastError,
        k.ZikSales, k.ZikPreviousSales, k.ZikListingsWithSales, k.ZikListingsReturned, k.ZikTotalListings, k.ZikAveragePrice, k.ZikSellers, k.ZikAmazonDropshipListings,
        k.TerapeakAt, k.TerapeakSold, k.TerapeakPreviousSold, k.TerapeakSellThroughPercent, k.TerapeakSellers, k.TerapeakAveragePrice, k.TerapeakPriceChangePercent,
        k.TerapeakRevenue, k.TerapeakActiveListings, k.Score, k.PreviousScore, k.Heat.ToString(), k.HotSince, ResearchScoring.IsRising(k), k.CreatedAt, k.CreatedByAgent);

    public static ResearchSellerDto ToDto(ResearchSeller s, int itemCount) => new(
        s.Id, s.SellerName, s.Source.ToString(), s.SourceDetail, s.Status.ToString(), s.NextRunAt, s.LastRunAt, s.RunCount, s.LastError,
        s.ActiveListings, s.SellThroughPercent, s.QuantitySold, s.PreviousQuantitySold, s.TotalEarnings, s.AveragePrice, s.Feedback, s.CountryCode,
        s.IsAmazonDropship, s.IsWalmartDropship, s.IsAliDropship, s.Score, s.Heat.ToString(), itemCount, s.CreatedAt);

    /// <summary>Sự kiện mùa vụ sắp tới (keyword nguồn ZikEvent, SourceDetail "Tên (dd/MM)"), kèm keyword điểm cao nhất.</summary>
    private async Task<IReadOnlyList<ResearchEventDto>> EventsAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var rows = await _db.ResearchKeywords.AsNoTracking()
            .Where(k => k.Source == ResearchKeywordSource.ZikEvent && k.Status == ResearchStatus.Active && k.SourceDetail != null)
            .ToListAsync(cancellationToken);
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        return rows.GroupBy(k => k.SourceDetail!)
            .Select(g => (Detail: g.Key, Date: EventDate(g.Key, today), Rows: g.ToList()))
            .Where(e => e.Date is null || e.Date >= today)
            .OrderBy(e => e.Date ?? DateOnly.MaxValue)
            .Take(6)
            .Select(e => new ResearchEventDto(
                EventName(e.Detail),
                e.Date,
                e.Rows.Count,
                e.Rows.Count(k => k.Heat == ResearchHeat.Hot),
                e.Rows.OrderBy(k => k.Score == null).ThenByDescending(k => k.Score).Take(5).Select(k => ToDto(k)).ToList()))
            .ToList();
    }

    private static DateOnly? EventDate(string detail, DateOnly today)
    {
        var open = detail.LastIndexOf('(');
        if (open < 0 || !detail.EndsWith(')')) return null;
        if (!DateOnly.TryParseExact(detail[(open + 1)..^1], "dd/MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)) return null;
        var date = new DateOnly(today.Year, parsed.Month, parsed.Day);
        return date < today.AddDays(-1) ? date.AddYears(1) : date;
    }

    private static string EventName(string detail)
    {
        var open = detail.LastIndexOf('(');
        return open > 0 ? detail[..open].Trim() : detail;
    }

    private static double Growth(ResearchKeyword k) =>
        k.TerapeakPreviousSold is > 0 && k.TerapeakSold is { } sold ? sold / (double)k.TerapeakPreviousSold.Value
        : k.ZikPreviousSales is > 0 && k.ZikSales is { } sales ? sales / (double)k.ZikPreviousSales.Value
        : 0;

    private async Task<Dictionary<string, int>> SellerItemCountsAsync(List<string> sellers, CancellationToken cancellationToken)
    {
        if (sellers.Count == 0) return new Dictionary<string, int>(StringComparer.Ordinal);
        var rows = await _db.TrendingItems.AsNoTracking()
            .Where(i => i.EbaySeller != null && sellers.Contains(i.EbaySeller.ToLower()))
            .GroupBy(i => i.EbaySeller!.ToLower()).Select(g => new { g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(r => r.Key, r => r.Count, StringComparer.Ordinal);
    }

    private async Task<Dictionary<long, string>> ScanNamesAsync(IEnumerable<TrendingItem> items, CancellationToken cancellationToken)
    {
        var ids = items.Where(i => i.OriginRef.HasValue).Select(i => i.OriginRef!.Value).Distinct().ToList();
        if (ids.Count == 0) return [];
        return await _db.ZikScans.AsNoTracking().Where(s => ids.Contains(s.ZikScanId)).ToDictionaryAsync(s => s.ZikScanId, s => s.Name, cancellationToken);
    }

    private static string? ScanName(Dictionary<long, string> names, TrendingItem item) =>
        item.OriginRef is { } id && names.TryGetValue(id, out var name) ? name : null;

    private static IQueryable<ResearchKeyword> SortKeywords(IQueryable<ResearchKeyword> rows, string? sort, string? dir)
    {
        var asc = string.Equals(dir, "asc", StringComparison.OrdinalIgnoreCase);
        IOrderedQueryable<ResearchKeyword> ordered = (sort ?? "score").ToLowerInvariant() switch
        {
            "zik" => asc ? rows.OrderBy(k => k.ZikSales == null).ThenBy(k => k.ZikSales) : rows.OrderBy(k => k.ZikSales == null).ThenByDescending(k => k.ZikSales),
            "terapeak" => asc ? rows.OrderBy(k => k.TerapeakSold == null).ThenBy(k => k.TerapeakSold) : rows.OrderBy(k => k.TerapeakSold == null).ThenByDescending(k => k.TerapeakSold),
            "sellthrough" => asc ? rows.OrderBy(k => k.TerapeakSellThroughPercent == null).ThenBy(k => k.TerapeakSellThroughPercent) : rows.OrderBy(k => k.TerapeakSellThroughPercent == null).ThenByDescending(k => k.TerapeakSellThroughPercent),
            "price" => asc ? rows.OrderBy(k => (k.TerapeakAveragePrice ?? k.ZikAveragePrice) == null).ThenBy(k => k.TerapeakAveragePrice ?? k.ZikAveragePrice) : rows.OrderBy(k => (k.TerapeakAveragePrice ?? k.ZikAveragePrice) == null).ThenByDescending(k => k.TerapeakAveragePrice ?? k.ZikAveragePrice),
            "lastrun" => asc ? rows.OrderBy(k => k.LastRunAt == null).ThenBy(k => k.LastRunAt) : rows.OrderBy(k => k.LastRunAt == null).ThenByDescending(k => k.LastRunAt),
            "created" => asc ? rows.OrderBy(k => k.CreatedAt) : rows.OrderByDescending(k => k.CreatedAt),
            "keyword" => asc ? rows.OrderBy(k => k.Keyword) : rows.OrderByDescending(k => k.Keyword),
            _ => asc ? rows.OrderBy(k => k.Score == null).ThenBy(k => k.Score) : rows.OrderBy(k => k.Score == null).ThenByDescending(k => k.Score).ThenByDescending(k => k.ZikSales)
        };
        return ordered.ThenBy(k => k.Id);
    }

    private static (List<Guid> Ids, ResearchStatus Next) ParseStatusRequest(ResearchStatusRequest request)
    {
        var ids = (request.Ids ?? []).Distinct().ToList();
        if (ids.Count == 0) throw new AppException(400, "Chưa chọn dòng nào.", "validation_error");
        if (ids.Count > 500) throw new AppException(400, "Mỗi lần đổi tối đa 500 dòng.", "validation_error");
        if (!TryParse<ResearchStatus>(request.Status, out var next) || next == ResearchStatus.Proposed)
        {
            throw new AppException(400, "Trạng thái chỉ được là Active, Paused hoặc Rejected.", "validation_error");
        }

        return (ids, next);
    }

    private static List<string> SplitLines(string? text)
    {
        var lines = (text ?? string.Empty).Split(['\n', '\r', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(l => l.Length > 0).ToList();
        if (lines.Count == 0) throw new AppException(400, "Nhập ít nhất một dòng.", "validation_error");
        if (lines.Count > MaxLinesPerAdd) throw new AppException(400, $"Mỗi lần thêm tối đa {MaxLinesPerAdd} dòng.", "validation_error");
        return lines;
    }

    private static ResearchSettingsDto ToSettings(ZikConnection c) =>
        new(c.ResearchEnabled, c.ResearchIntervalSeconds, c.ResearchDailyCap, c.ResearchMinItemSales, c.ResearchMinPrice, c.ResearchMaxPrice, c.AgentKeywordsNeedReview,
            c.ExplorerEnabled, c.CatalogDailyCap, c.ZikRateMax);

    private void Audit(User actor, string action, object metadata) => _db.AuditLogs.Add(new AuditLog
    {
        Id = Guid.NewGuid(),
        ActorUserId = actor.Id,
        Action = action,
        EntityType = "Research",
        MetadataJson = JsonSerializer.Serialize(metadata)
    });

    private static bool TryParse<T>(string? value, out T parsed) where T : struct, Enum =>
        Enum.TryParse(value, ignoreCase: true, out parsed) && Enum.IsDefined(parsed);
}

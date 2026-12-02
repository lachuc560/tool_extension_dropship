using System.Text.Json;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Trending.Research;
using EbayManager.Api.Integrations.Zik;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Trending;

/// <summary>Đọc / lọc danh sách trending, đổi trạng thái, trạng thái kết nối ZIK và cài đặt tự quét.</summary>
public class TrendingQueryService
{
    private const int MaxBulk = 200;
    private readonly AppDbContext _db;
    private readonly IZikClient _zik;
    private readonly TimeProvider _time;
    private readonly AgentTaskService _tasks;

    public TrendingQueryService(AppDbContext db, IZikClient zik, TimeProvider time, AgentTaskService tasks)
    {
        _db = db;
        _zik = zik;
        _time = time;
        _tasks = tasks;
    }

    public static void EnsureCanView(User actor)
    {
        if (actor.Role == UserRole.Accountant)
        {
            throw new AppException(403, "Vai trò Kế toán không dùng trang Sản phẩm trending.", "forbidden");
        }
    }

    public static void EnsureCanManage(User actor)
    {
        if (actor.Role is not (UserRole.SystemAdmin or UserRole.TeamAdmin))
        {
            throw new AppException(403, "Chỉ Admin được đồng bộ hoặc quét ZIK (tốn lượt trong gói).", "forbidden");
        }
    }

    /// <summary>Người duyệt đề xuất của AI agent: Admin, hoặc nhân viên được Admin bật "Duyệt đề xuất AI agent".</summary>
    public static bool CanReview(User actor) =>
        actor.Role is UserRole.SystemAdmin or UserRole.TeamAdmin || (actor.Role == UserRole.Employee && actor.CanReviewAgentProposals);

    public static void EnsureCanReview(User actor)
    {
        if (!CanReview(actor))
        {
            throw new AppException(403, "Chỉ Admin hoặc nhân viên được chỉ định mới duyệt đề xuất của trợ lý AI.", "forbidden");
        }
    }

    public static void EnsureSystemAdmin(User actor)
    {
        if (actor.Role != UserRole.SystemAdmin)
        {
            throw new AppException(403, "Chỉ quản trị hệ thống được đổi cài đặt ZIK.", "forbidden");
        }
    }

    public async Task<TrendingPageDto> ListAsync(TrendingQuery query, CancellationToken cancellationToken)
    {
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 10, 200);
        var filtered = ApplyFilters(_db.TrendingItems.AsNoTracking(), query);

        var byStatus = await filtered.GroupBy(x => x.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
        int Count(TrendingStatus status) => byStatus.FirstOrDefault(x => x.Key == status)?.Count ?? 0;
        var counts = new TrendingCountsDto(Count(TrendingStatus.New), Count(TrendingStatus.Shortlisted), Count(TrendingStatus.Imported), Count(TrendingStatus.Dismissed), Count(TrendingStatus.Proposed));

        if (TryParse<TrendingStatus>(query.Status, out var status)) filtered = filtered.Where(x => x.Status == status);
        var total = await filtered.CountAsync(cancellationToken);
        var items = await Sort(filtered, query.Sort, query.Dir).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);

        var scanIds = items.Where(x => x.OriginRef.HasValue).Select(x => x.OriginRef!.Value).Distinct().ToList();
        var scanNames = await _db.ZikScans.AsNoTracking().Where(x => scanIds.Contains(x.ZikScanId))
            .ToDictionaryAsync(x => x.ZikScanId, x => x.Name, cancellationToken);
        var suppliers = await _db.TrendingItems.AsNoTracking().GroupBy(x => x.Supplier)
            .Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken);

        var pageIds = items.Select(x => x.Id).ToList();
        var importing = (await _db.AgentTasks
            .Where(t => t.Type == AgentTaskType.Import && t.TrendingItemId != null && pageIds.Contains(t.TrendingItemId.Value)
                && (t.Status == AgentTaskStatus.Queued || t.Status == AgentTaskStatus.Leased))
            .Select(t => t.TrendingItemId!.Value).ToListAsync(cancellationToken)).ToHashSet();
        // Walmart máy chủ nhập bằng dữ liệu ZIK: lần thử gần nhất thất bại (thiếu giá / ảnh…) thì không hiện "Chờ nhập kho" (lý do ở tab AI agent).
        var retryBefore = _time.GetUtcNow() - WalmartZikImporter.RetryAfter;
        var serverFailed = (await _db.AgentTasks
            .Where(t => t.Type == AgentTaskType.Import && t.Status == AgentTaskStatus.Failed && t.CompletedBy == WalmartZikImporter.ImportedBy
                && t.CreatedAt > retryBefore && t.TrendingItemId != null && pageIds.Contains(t.TrendingItemId.Value))
            .Select(t => t.TrendingItemId!.Value).ToListAsync(cancellationToken)).ToHashSet();
        return new TrendingPageDto(
            items.Select(x => ToDto(x, x.OriginRef is { } id && scanNames.TryGetValue(id, out var name) ? name : null) with { ImportQueued = importing.Contains(x.Id) || WalmartZikImporter.Waiting(x) && !serverFailed.Contains(x.Id) }).ToList(),
            total,
            page,
            pageSize,
            counts,
            suppliers.OrderByDescending(x => x.Count).Select(x => new TrendingSupplierCountDto(x.Key.ToString(), x.Count)).ToList());
    }

    public async Task<TrendingItemDto> UpdateStatusAsync(User actor, Guid id, string? status, CancellationToken cancellationToken)
    {
        var next = ParseSettableStatus(status);
        var item = await _db.TrendingItems.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw new AppException(404, "Không tìm thấy sản phẩm trending.", "not_found");
        if (item.Status == TrendingStatus.Imported)
        {
            throw new AppException(409, "Sản phẩm đã nhập vào nguồn — không đổi trạng thái được.", "already_imported");
        }

        if (item.Status == TrendingStatus.Proposed) EnsureCanReview(actor);
        Apply(item, next, actor.Id);
        var import = item.Status == TrendingStatus.Shortlisted ? await _tasks.EnsureImportTaskAsync(item, actor.Id, cancellationToken) : null;
        if (item.Status != TrendingStatus.Shortlisted) await _tasks.CancelImportAsync(item, cancellationToken);
        _db.AuditLogs.Add(Audit(actor.Id, item.Id.ToString(), new { status = next.ToString(), count = 1 }));
        await _db.SaveChangesAsync(cancellationToken);
        var queued = import is not null || WalmartZikImporter.Waiting(item) || await _db.AgentTasks.AnyAsync(t => t.Type == AgentTaskType.Import && t.TrendingItemId == item.Id
            && (t.Status == AgentTaskStatus.Queued || t.Status == AgentTaskStatus.Leased), cancellationToken);
        return ToDto(item, null) with { ImportQueued = queued };
    }

    public async Task<BulkTrendingStatusResult> BulkUpdateStatusAsync(User actor, BulkTrendingStatusRequest request, CancellationToken cancellationToken)
    {
        var next = ParseSettableStatus(request.Status);
        var ids = (request.Ids ?? []).Distinct().ToList();
        if (ids.Count == 0) throw new AppException(400, "Chưa chọn sản phẩm nào.", "validation_error");
        if (ids.Count > MaxBulk) throw new AppException(400, $"Mỗi lần đổi tối đa {MaxBulk} sản phẩm.", "validation_error");

        var items = await _db.TrendingItems.Where(x => ids.Contains(x.Id)).ToListAsync(cancellationToken);
        var updated = 0;
        var reviewer = CanReview(actor);
        foreach (var item in items.Where(x => x.Status != TrendingStatus.Imported && (reviewer || x.Status != TrendingStatus.Proposed)))
        {
            Apply(item, next, actor.Id);
            await QueueImportAsync(item, cancellationToken);
            updated++;
        }

        _db.AuditLogs.Add(Audit(actor.Id, null, new { status = next.ToString(), count = updated }));
        await _db.SaveChangesAsync(cancellationToken);
        return new BulkTrendingStatusResult(updated, ids.Count - updated);
    }

    public async Task<ZikStatusDto> GetStatusAsync(User actor, CancellationToken cancellationToken)
    {
        var connection = await _db.GetZikConnectionAsync(cancellationToken);
        var scans = await _db.ZikScans.AsNoTracking().OrderByDescending(x => x.ZikCreatedAt).Take(5)
            .Select(x => new ZikScanDto(x.ZikScanId, x.Name, x.Supplier, x.ItemFound, x.ItemsPulled, x.ZikCreatedAt, x.StartedByApp))
            .ToListAsync(cancellationToken);
        ZikSyncResult? stats = null;
        if (!string.IsNullOrWhiteSpace(connection.LastSyncStatsJson))
        {
            try { stats = JsonSerializer.Deserialize<ZikSyncResult>(connection.LastSyncStatsJson); }
            catch (JsonException) { stats = null; }
        }

        var configured = _zik.IsConfigured;
        return new ZikStatusDto(
            configured,
            configured && connection.LastLoginAt is not null && connection.LastLoginError is null && !connection.LoginBlocked,
            connection.LastLoginError,
            connection.LoginBlocked,
            connection.LastLoginAt,
            ZikYield.ActiveUntil(connection, _time.GetUtcNow()),
            connection.SessionTakenAt,
            connection.LastSyncAt,
            connection.LastSyncError,
            connection.LastSyncErrorCode,
            stats,
            connection.AutopilotScansLeft,
            connection.AutopilotScanLimit,
            connection.LimitsCheckedAt,
            ToSettings(connection),
            connection.LastAutoScanAt,
            configured && connection.AutoScanEnabled ? NextAutoScan(connection, _time.GetUtcNow()) : null,
            scans,
            actor.Role is UserRole.SystemAdmin or UserRole.TeamAdmin,
            actor.Role == UserRole.SystemAdmin,
            CanReview(actor));
    }

    public async Task<ZikSettingsDto> UpdateSettingsAsync(User actor, ZikSettingsDto request, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        var f = request.Filters;
        if (request.EveryDays is < 1 or > 30) errors["everyDays"] = ["Giãn cách từ 1 đến 30 ngày."];
        if (request.Reserve is < 0 or > 10) errors["reserve"] = ["Số lượt chừa lại từ 0 đến 10."];
        if (f is null)
        {
            errors["filters"] = ["Thiếu bộ lọc."];
        }
        else
        {
            if (string.IsNullOrWhiteSpace(f.Name) || f.Name.Trim().Length > 60) errors["filters.name"] = ["Tên bộ lọc 1–60 ký tự."];
            if (f.SaleRange is not (7 or 14 or 30)) errors["filters.saleRange"] = ["Khoảng ngày tính bán chỉ 7, 14 hoặc 30."];
            if (f.PriceFrom < 0 || f.PriceTo <= f.PriceFrom || f.PriceTo > 10_000) errors["filters.price"] = ["Giá đến phải lớn hơn giá từ, tối đa $10.000."];
            if (f.SalesFrom is < 0 or > 10_000) errors["filters.salesFrom"] = ["Số bán tối thiểu từ 0 đến 10.000."];
            if (f.CompetitionFrom is < 0 or > 1_000) errors["filters.competitionFrom"] = ["Cạnh tranh tối thiểu từ 0 đến 1.000."];
            if (f.NumberOfProducts is < 10 or > 200) errors["filters.numberOfProducts"] = ["Số sản phẩm mỗi lượt từ 10 đến 200."];
        }

        if (errors.Count > 0) throw new AppException(400, "Cài đặt tự quét không hợp lệ.", "validation_error", errors);

        var connection = await _db.GetZikConnectionAsync(cancellationToken);
        connection.AutoScanEnabled = request.Enabled;
        connection.AutoScanEveryDays = request.EveryDays;
        connection.AutoScanReserve = request.Reserve;
        connection.AutoScanFiltersJson = ZikConnectionAccess.SerializeFilters(new ZikAutopilotFilters
        {
            Name = f!.Name.Trim(),
            Supplier = "US",
            SaleRange = f.SaleRange,
            PriceFrom = f.PriceFrom,
            PriceTo = f.PriceTo,
            SalesFrom = f.SalesFrom,
            CompetitionFrom = f.CompetitionFrom,
            NumberOfProducts = f.NumberOfProducts
        });
        connection.UpdatedAt = _time.GetUtcNow();
        _db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = actor.Id,
            Action = "trending.settings",
            EntityType = "ZikConnection",
            EntityId = connection.Id.ToString(),
            MetadataJson = JsonSerializer.Serialize(request)
        });
        await _db.SaveChangesAsync(cancellationToken);
        return ToSettings(connection);
    }

    /// <summary>Duyệt đề xuất sản phẩm của agent: Proposed → Mới (approve) hoặc Bỏ qua. Dòng không ở Proposed bỏ qua.</summary>
    public async Task<Research.ReviewResult> ReviewAsync(User actor, Research.ReviewRequest request, CancellationToken cancellationToken)
    {
        EnsureCanReview(actor);
        var ids = (request.Ids ?? []).Distinct().ToList();
        if (ids.Count == 0) throw new AppException(400, "Chưa chọn đề xuất nào.", "validation_error");
        if (ids.Count > MaxBulk) throw new AppException(400, $"Mỗi lần duyệt tối đa {MaxBulk} đề xuất.", "validation_error");
        var items = await _db.TrendingItems.Where(x => ids.Contains(x.Id) && x.Status == TrendingStatus.Proposed).ToListAsync(cancellationToken);
        foreach (var item in items)
        {
            Apply(item, request.Approve ? TrendingStatus.New : TrendingStatus.Dismissed, actor.Id);
        }

        _db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = actor.Id,
            Action = "trending.review",
            EntityType = "TrendingItem",
            MetadataJson = JsonSerializer.Serialize(new { approve = request.Approve, count = items.Count })
        });
        await _db.SaveChangesAsync(cancellationToken);
        return new Research.ReviewResult(items.Count, ids.Count - items.Count);
    }

    /// <summary>"Nhờ agent tìm nguồn": tạo việc AmazonMatch (không trùng việc đang mở).</summary>
    public async Task<bool> RequestSupplierAsync(User actor, Guid id, Research.AgentTaskService tasks, CancellationToken cancellationToken)
    {
        var item = await _db.TrendingItems.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw new AppException(404, "Không tìm thấy sản phẩm trending.", "not_found");
        if (item.SupplierItemId is not null)
        {
            throw new AppException(409, "Sản phẩm đã có mã hàng nguồn.", "already_has_supplier");
        }

        var task = await tasks.EnsureAmazonMatchTaskAsync(item, 50, actor.Id, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        return task is not null;
    }

    /// <summary>Đồng bộ tay: chống bấm liên tục (2 phút). Trả false khi vừa yêu cầu.</summary>
    public async Task<bool> MarkSyncRequestedAsync(CancellationToken cancellationToken)
    {
        if (!_zik.IsConfigured) throw new AppException(409, "Máy chủ chưa có ZIK_EMAIL / ZIK_PASSWORD trong .env.", "zik_not_configured");
        var connection = await _db.GetZikConnectionAsync(cancellationToken);
        var now = _time.GetUtcNow();
        if (ZikYield.ActiveUntil(connection, now) is { } until) throw ZikYield.Conflict(until);
        if (connection.LastSyncRequestedAt is { } last && now - last < TimeSpan.FromMinutes(2)) return false;
        connection.LastSyncRequestedAt = now;
        await _db.SaveChangesAsync(cancellationToken);
        return true;
    }

    private static IQueryable<TrendingItem> ApplyFilters(IQueryable<TrendingItem> items, TrendingQuery query)
    {
        if (TryParse<TrendingSupplier>(query.Supplier, out var supplier)) items = items.Where(x => x.Supplier == supplier);
        if (TryParse<TrendingOrigin>(query.Origin, out var origin)) items = items.Where(x => x.Origin == origin);
        if (query.MinSales is { } minSales) items = items.Where(x => x.Sales >= minSales);
        if (query.MinProfit is { } minProfit) items = items.Where(x => x.Profit >= minProfit);
        if (query.MinRoi is { } minRoi) items = items.Where(x => x.RoiPercent >= minRoi);
        if (query.MinPrice is { } minPrice) items = items.Where(x => (x.SupplierPrice ?? x.EbayPrice) >= minPrice);
        if (query.MaxPrice is { } maxPrice) items = items.Where(x => (x.SupplierPrice ?? x.EbayPrice) <= maxPrice);
        if (query.KeywordId is { } keywordId) items = items.Where(x => x.ResearchKeywordId == keywordId);
        if (query.MinScore is { } minScore) items = items.Where(x => x.Score >= minScore);
        if (!string.IsNullOrWhiteSpace(query.Seller))
        {
            var seller = query.Seller.Trim().ToLowerInvariant();
            items = items.Where(x => x.EbaySeller != null && x.EbaySeller.ToLower() == seller);
        }

        if (query.Rising == true) items = items.Where(RisingExpression);
        var search = query.Search?.Trim();
        if (!string.IsNullOrEmpty(search))
        {
            var lower = search.ToLowerInvariant();
            var upper = search.ToUpperInvariant();
            items = items.Where(x =>
                x.SupplierItemId == upper
                || x.EbayItemId == search
                || (x.EbayTitle != null && x.EbayTitle.ToLower().Contains(lower))
                || (x.SupplierTitle != null && x.SupplierTitle.ToLower().Contains(lower)));
        }

        return items;
    }

    /// <summary>Bản SQL của ResearchScoring.IsRising(TrendingItem).</summary>
    public static readonly System.Linq.Expressions.Expression<Func<TrendingItem, bool>> RisingExpression = x =>
        (x.PreviousSales >= 5 && x.Sales * 10 >= x.PreviousSales * 13)
        || (x.SalesWindowDays == 30 && x.Sales >= 10 && x.Sales7d * 300 >= x.Sales * 91);

    // Postgres xếp NULL lên đầu khi DESC — đẩy dòng thiếu số xuống cuối cho mọi chiều.
    private static IQueryable<TrendingItem> Sort(IQueryable<TrendingItem> items, string? sort, string? dir)
    {
        var asc = string.Equals(dir, "asc", StringComparison.OrdinalIgnoreCase);
        var ordered = (sort ?? "score").ToLowerInvariant() switch
        {
            "score" => asc ? items.OrderBy(x => x.Score == null).ThenBy(x => x.Score) : items.OrderBy(x => x.Score == null).ThenByDescending(x => x.Score).ThenByDescending(x => x.LastSeenAt),
            "lastseen" => asc ? items.OrderBy(x => x.LastSeenAt) : items.OrderByDescending(x => x.LastSeenAt).ThenByDescending(x => x.Sales ?? 0),
            "sales" => asc ? items.OrderBy(x => x.Sales == null).ThenBy(x => x.Sales) : items.OrderBy(x => x.Sales == null).ThenByDescending(x => x.Sales),
            "profit" => asc ? items.OrderBy(x => x.Profit == null).ThenBy(x => x.Profit) : items.OrderBy(x => x.Profit == null).ThenByDescending(x => x.Profit),
            "roi" => asc ? items.OrderBy(x => x.RoiPercent == null).ThenBy(x => x.RoiPercent) : items.OrderBy(x => x.RoiPercent == null).ThenByDescending(x => x.RoiPercent),
            "sellthrough" => asc ? items.OrderBy(x => x.SellThroughPercent == null).ThenBy(x => x.SellThroughPercent) : items.OrderBy(x => x.SellThroughPercent == null).ThenByDescending(x => x.SellThroughPercent),
            "price" => asc ? items.OrderBy(x => (x.SupplierPrice ?? x.EbayPrice) == null).ThenBy(x => x.SupplierPrice ?? x.EbayPrice) : items.OrderBy(x => (x.SupplierPrice ?? x.EbayPrice) == null).ThenByDescending(x => x.SupplierPrice ?? x.EbayPrice),
            _ => asc ? items.OrderBy(x => x.LastSeenAt) : items.OrderByDescending(x => x.LastSeenAt).ThenByDescending(x => x.Sales ?? 0)
        };
        // Cả lượt đồng bộ cùng một LastSeenAt → cần khóa phân định cuối để LIMIT/OFFSET không lặp/sót dòng giữa các trang.
        return ordered.ThenBy(x => x.Id);
    }

    private static TrendingStatus ParseSettableStatus(string? status)
    {
        if (!TryParse<TrendingStatus>(status, out var parsed) || parsed is TrendingStatus.Imported or TrendingStatus.Proposed)
        {
            throw new AppException(400, "Trạng thái chỉ được là Mới, Đã chọn hoặc Bỏ qua.", "validation_error");
        }

        return parsed;
    }

    /// <summary>"Chọn" sản phẩm đã có link Amazon / Walmart → xếp việc cho extension của người bấm nhập vào Kho nguồn; bỏ chọn → hủy việc còn chờ.</summary>
    private async Task QueueImportAsync(TrendingItem item, CancellationToken cancellationToken)
    {
        if (item.Status == TrendingStatus.Shortlisted) await _tasks.EnsureImportTaskAsync(item, item.StatusChangedByUserId, cancellationToken);
        else await _tasks.CancelImportAsync(item, cancellationToken);
    }

    private void Apply(TrendingItem item, TrendingStatus status, Guid actorId)
    {
        if (item.Status == TrendingStatus.Proposed && status != TrendingStatus.Proposed)
        {
            item.ReviewedAt = _time.GetUtcNow();
            item.ReviewedByUserId = actorId;
        }

        item.Status = status;
        item.StatusChangedAt = _time.GetUtcNow();
        item.StatusChangedByUserId = actorId;
    }

    private static AuditLog Audit(Guid actorId, string? entityId, object metadata) => new()
    {
        Id = Guid.NewGuid(),
        ActorUserId = actorId,
        Action = "trending.status",
        EntityType = "TrendingItem",
        EntityId = entityId,
        MetadataJson = JsonSerializer.Serialize(metadata)
    };

    private static bool TryParse<T>(string? value, out T parsed) where T : struct, Enum =>
        Enum.TryParse(value, ignoreCase: true, out parsed) && Enum.IsDefined(parsed);

    private static ZikSettingsDto ToSettings(ZikConnection connection)
    {
        var f = ZikConnectionAccess.ReadFilters(connection);
        return new ZikSettingsDto(connection.AutoScanEnabled, connection.AutoScanEveryDays, connection.AutoScanReserve,
            new ZikFiltersDto(f.Name, f.SaleRange, f.PriceFrom, f.PriceTo, f.SalesFrom, f.CompetitionFrom, f.NumberOfProducts));
    }

    /// <summary>Lần kiểm tự quét kế tiếp: 02:30 UTC đầu tiên sau mốc tới hạn (lịch Hangfire "30 2 * * *").</summary>
    private static DateTimeOffset? NextAutoScan(ZikConnection connection, DateTimeOffset now)
    {
        if (connection.ConnectedSince is not { } since) return null; // chưa đăng nhập ZIK được lần nào
        var due = connection.LastAutoScanAt is { } last ? last.AddDays(connection.AutoScanEveryDays).AddHours(-1) : now;
        var grace = since.AddHours(24);
        if (due < grace) due = grace;
        if (due < now) due = now;
        var run = new DateTimeOffset(due.UtcDateTime.Date, TimeSpan.Zero).AddHours(2).AddMinutes(30);
        return run < due ? run.AddDays(1) : run;
    }

    public static TrendingItemDto ToDto(TrendingItem x, string? originName) => new(
        x.Id, x.Supplier.ToString(), x.SupplierItemId, x.SupplierUrl, x.SupplierTitle, x.SupplierPrice, x.SupplierImageUrl,
        x.EbayItemId, x.EbayUrl, x.EbayTitle, x.EbayPrice, x.EbayImageUrl, x.EbaySeller,
        x.Sales, x.SalesWindowDays, x.TotalSold, x.Competition, x.Profit, x.RoiPercent, x.SellThroughPercent, x.SuccessRatePercent, x.IsFire,
        x.Origin.ToString(), x.OriginRef, originName, x.FirstSeenAt, x.LastSeenAt, x.TimesSeen,
        x.Status.ToString(), x.StatusChangedAt, x.SourceProductId,
        x.Score, x.PreviousSales, x.Sales7d, Research.ResearchScoring.IsRising(x), x.Upc, x.ResearchKeywordId, x.OriginKeyword,
        x.ProposedByAgent, x.ProposalReason, x.EvidenceJson, x.SupplierFoundBy, x.SupplierRating, x.SupplierReviews, x.ReviewedAt,
        x.SupplierPrime, x.SupplierInStock, x.SupplierCheckedAt, x.SupplierPriceAt, x.SupplierPreviousPrice);
}

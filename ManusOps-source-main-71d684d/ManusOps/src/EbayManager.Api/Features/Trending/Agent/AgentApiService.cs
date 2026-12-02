using System.Text.Json;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Trending.Research;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Trending.Agent;

/// <summary>
/// Việc AI agent (Muse / Grokbot) được làm qua /api/agent: đọc kho + phản hồi của người, đề xuất keyword / seller / sản phẩm,
/// nhận việc tra cứu. Luật "AI chỉ đề xuất": sản phẩm agent đưa vào ở trạng thái Proposed, chỉ người duyệt mới chuyển sang Mới;
/// agent không Chọn / Nhập / đăng gì. Mọi lệnh ghi audit.
/// </summary>
public class AgentApiService
{
    public const int MaxKeywordsPerRequest = 500;
    public const int KeywordDailyCap = 5000;
    public const int MaxProductsPerRequest = 100;
    public const int ProductDailyCap = 1000;
    public const int MaxSellersPerRequest = 200;
    private const int MaxEvidenceBytes = 8 * 1024;

    private readonly AppDbContext _db;
    private readonly ResearchCatalog _catalog;
    private readonly AgentTaskService _tasks;
    private readonly TimeProvider _time;

    public AgentApiService(AppDbContext db, ResearchCatalog catalog, AgentTaskService tasks, TimeProvider time)
    {
        _db = db;
        _catalog = catalog;
        _tasks = tasks;
        _time = time;
    }

    public async Task<AgentMeDto> MeAsync(UserApiKey key, CancellationToken cancellationToken)
    {
        var dayStart = DayStart();
        var connection = await _db.GetZikConnectionAsync(cancellationToken);
        var queued = await _db.AgentTasks.Where(t => t.Status == AgentTaskStatus.Queued)
            .GroupBy(t => t.Type).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
        return new AgentMeDto(
            key.Name,
            key.Kind.ToString(),
            await _db.ResearchKeywords.CountAsync(k => k.CreatedByApiKeyId == key.Id && k.CreatedAt >= dayStart, cancellationToken),
            KeywordDailyCap,
            await _db.TrendingItems.CountAsync(i => i.ProposedByApiKeyId == key.Id && i.FirstSeenAt >= dayStart, cancellationToken),
            ProductDailyCap,
            await _db.AgentTasks.CountAsync(t => t.LeasedByApiKeyId == key.Id && t.Status == AgentTaskStatus.Done && t.CompletedAt >= dayStart, cancellationToken),
            connection.AgentKeywordsNeedReview,
            queued.ToDictionary(q => TaskTypeName(q.Key), q => q.Count));
    }

    /// <summary>Việc nội bộ của team giữ khóa: mọi việc đang mở và việc xong/hủy trong 24 giờ gần nhất. Chỉ đọc — không đường nào ở đây sửa việc.</summary>
    public async Task<IReadOnlyList<AgentWorkTaskRow>> WorkTasksAsync(UserApiKey key, CancellationToken cancellationToken)
    {
        var recent = _time.GetUtcNow().AddDays(-1);
        var rows = await _db.WorkTasks.AsNoTracking()
            .Where(t => t.TeamId == key.TeamId)
            .Where(t => (t.Status != WorkTaskStatus.Done && t.Status != WorkTaskStatus.Cancelled) || t.UpdatedAt >= recent)
            .OrderBy(t => t.Deadline == null).ThenBy(t => t.Deadline).ThenByDescending(t => t.CreatedAt)
            .Take(500)
            .Select(t => new AgentWorkTaskRow(t.Id, t.Title, t.Type.ToString(), t.Department.ToString(), t.Priority.ToString(), t.Status.ToString(), t.Deadline,
                t.LinkedEntityReference, t.Assignee != null ? t.Assignee.Email : null, t.Assignee != null ? t.Assignee.DisplayName : null,
                t.CreatedBy != null ? t.CreatedBy.DisplayName : null, t.CreatedAt, t.UpdatedAt, t.CompletedAt))
            .ToListAsync(cancellationToken);
        return rows;
    }

    public async Task<IReadOnlyList<AgentKeywordRow>> KeywordsAsync(string? status, string? heat, DateTimeOffset? since, int page, CancellationToken cancellationToken)
    {
        var rows = _db.ResearchKeywords.AsNoTracking();
        if (Enum.TryParse<ResearchStatus>(status, true, out var parsedStatus)) rows = rows.Where(k => k.Status == parsedStatus);
        if (Enum.TryParse<ResearchHeat>(heat, true, out var parsedHeat)) rows = rows.Where(k => k.Heat == parsedHeat);
        if (since?.ToUniversalTime() is { } from) rows = rows.Where(k => k.LastRunAt >= from || k.CreatedAt >= from);
        var list = await rows.OrderBy(k => k.Score == null).ThenByDescending(k => k.Score).ThenBy(k => k.Keyword)
            .Skip((Math.Max(1, page) - 1) * 500).Take(500).ToListAsync(cancellationToken);
        return list.Select(k => new AgentKeywordRow(k.Keyword, k.Source.ToString(), k.Status.ToString(), k.Heat.ToString(), k.Score, k.ZikSales, k.TerapeakSold,
            k.TerapeakSellThroughPercent, k.TerapeakAveragePrice ?? k.ZikAveragePrice, k.TerapeakSellers ?? k.ZikSellers, k.LastRunAt, ResearchScoring.IsRising(k))).ToList();
    }

    /// <summary>Phản hồi của người (Đã chọn / Đã nhập / Bỏ qua…) để agent học sản phẩm nào được chọn.</summary>
    public async Task<IReadOnlyList<AgentProductRow>> ProductsAsync(string? status, DateTimeOffset? since, int page, CancellationToken cancellationToken)
    {
        var rows = _db.TrendingItems.AsNoTracking();
        if (Enum.TryParse<TrendingStatus>(status, true, out var parsed)) rows = rows.Where(i => i.Status == parsed);
        if (since?.ToUniversalTime() is { } from) rows = rows.Where(i => i.StatusChangedAt >= from || i.LastSeenAt >= from);
        var list = await rows.OrderByDescending(i => i.StatusChangedAt ?? i.LastSeenAt).ThenBy(i => i.Id)
            .Skip((Math.Max(1, page) - 1) * 200).Take(200).ToListAsync(cancellationToken);
        return list.Select(i => new AgentProductRow(i.EbayItemId, i.EbayTitle, i.EbayPrice, i.Supplier.ToString(), i.SupplierItemId, i.SupplierPrice,
            i.Sales, i.Score, i.Status.ToString(), i.Origin.ToString(), i.OriginKeyword, i.ProposedByAgent, i.StatusChangedAt, i.LastSeenAt)).ToList();
    }

    public async Task<ResearchAddResult> ProposeKeywordsAsync(UserApiKey key, AgentKeywordsRequest request, CancellationToken cancellationToken)
    {
        var inputs = request.Keywords ?? [];
        if (inputs.Count == 0) throw new AppException(400, "keywords rỗng.", "validation_error");
        if (inputs.Count > MaxKeywordsPerRequest) throw new AppException(400, $"Mỗi lệnh tối đa {MaxKeywordsPerRequest} keyword.", "validation_error");
        var now = _time.GetUtcNow();
        var today = await _db.ResearchKeywords.CountAsync(k => k.CreatedByApiKeyId == key.Id && k.CreatedAt >= DayStart(), cancellationToken);
        if (today + inputs.Count > KeywordDailyCap)
        {
            throw new AppException(429, $"Khóa này đã thêm {today} keyword hôm nay (trần {KeywordDailyCap}/ngày).", "agent_daily_cap");
        }

        var connection = await _db.GetZikConnectionAsync(cancellationToken);
        var result = await _catalog.AddKeywordsAsync(
            inputs.Select(i => new KeywordCandidate(i.Keyword ?? string.Empty, Detail: Shorten(i.Niche, 200) ?? key.Name, Reason: Shorten(i.Reason, 1000), Priority: 2)),
            ResearchKeywordSource.Agent,
            new ResearchAddContext(now, ApiKeyId: key.Id, AgentName: key.Name,
                Status: connection.AgentKeywordsNeedReview ? ResearchStatus.Proposed : ResearchStatus.Active),
            cancellationToken);
        Audit(key, "agent.keywords", new { agent = key.Name, result.Added, result.Existing, result.Invalid });
        await _db.SaveChangesAsync(cancellationToken);
        return result;
    }

    public async Task<ResearchAddResult> ProposeSellersAsync(UserApiKey key, AgentSellersRequest request, CancellationToken cancellationToken)
    {
        var inputs = request.Sellers ?? [];
        if (inputs.Count == 0) throw new AppException(400, "sellers rỗng.", "validation_error");
        if (inputs.Count > MaxSellersPerRequest) throw new AppException(400, $"Mỗi lệnh tối đa {MaxSellersPerRequest} seller.", "validation_error");
        var result = await _catalog.AddSellersAsync(
            inputs.Select(i => new SellerCandidate(i.Seller ?? string.Empty, Detail: key.Name, Reason: Shorten(i.Reason, 1000), Priority: 2)),
            ResearchSellerSource.Agent, new ResearchAddContext(_time.GetUtcNow(), ApiKeyId: key.Id, AgentName: key.Name), cancellationToken);
        Audit(key, "agent.sellers", new { agent = key.Name, result.Added, result.Existing, result.Invalid });
        await _db.SaveChangesAsync(cancellationToken);
        return result;
    }

    /// <summary>
    /// Đề xuất sản phẩm. Listing eBay mới → dòng Proposed (chờ người duyệt). Listing đã có → chỉ bổ sung nguồn hàng nếu dòng chưa có,
    /// không đổi trạng thái người đã chọn.
    /// </summary>
    public async Task<AgentProposeResult> ProposeProductsAsync(UserApiKey key, AgentProductsRequest request, CancellationToken cancellationToken)
    {
        var inputs = request.Products ?? [];
        if (inputs.Count == 0) throw new AppException(400, "products rỗng.", "validation_error");
        if (inputs.Count > MaxProductsPerRequest) throw new AppException(400, $"Mỗi lệnh tối đa {MaxProductsPerRequest} sản phẩm.", "validation_error");
        var dayStart = DayStart();
        var today = await _db.TrendingItems.CountAsync(i => i.ProposedByApiKeyId == key.Id && i.FirstSeenAt >= dayStart, cancellationToken);
        if (today + inputs.Count > ProductDailyCap)
        {
            throw new AppException(429, $"Khóa này đã đề xuất {today} sản phẩm hôm nay (trần {ProductDailyCap}/ngày).", "agent_daily_cap");
        }

        var now = _time.GetUtcNow();
        var errors = new List<AgentRowError>();
        var valid = new List<(AgentProductInput Input, TrendingItem Item)>();
        for (var index = 0; index < inputs.Count; index++)
        {
            var (item, error) = ToItem(inputs[index], key);
            if (error is not null) errors.Add(new AgentRowError(index, error));
            else valid.Add((inputs[index], item!));
        }

        int created = 0, merged = 0, existingCount = 0;
        var ebayIds = valid.Select(v => v.Item.EbayItemId).Distinct().ToList();
        var existing = await _db.TrendingItems.Where(i => ebayIds.Contains(i.EbayItemId)).ToListAsync(cancellationToken);
        var keywordIds = await LinkKeywordsAsync(key, valid.Select(v => v.Input.Keyword), now, cancellationToken);
        var handled = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (input, item) in valid)
        {
            if (!handled.Add(item.EbayItemId)) continue;
            if (KeywordText.Normalize(input.Keyword) is { } kw && keywordIds.TryGetValue(kw, out var keywordId))
            {
                item.ResearchKeywordId = keywordId;
                item.OriginKeyword = kw;
            }

            // Cùng một listing có thể có vài dòng (mỗi nhà cung cấp một dòng): đúng nhà cung cấp trước, rồi dòng chưa rõ nguồn.
            var current = TrendingItemStore.Match(existing, item);
            if (current is null)
            {
                item.Id = Guid.NewGuid();
                item.FirstSeenAt = now;
                item.LastSeenAt = now;
                item.TimesSeen = 1;
                item.Status = TrendingStatus.Proposed;
                item.SalesUpdatedAt = item.Sales is null ? null : now;
                AgentTaskService.EstimateProfit(item);
                item.Score = ResearchScoring.ProductScore(item, null);
                _db.TrendingItems.Add(item);
                created++;
                continue;
            }

            if (current.SupplierItemId is null && item.SupplierItemId is not null && current.Status != TrendingStatus.Imported
                && (current.Supplier == TrendingSupplier.Unknown || current.Supplier == item.Supplier))
            {
                current.Supplier = item.Supplier;
                current.SupplierItemId = item.SupplierItemId;
                current.SupplierUrl = item.SupplierUrl;
                current.SupplierTitle = item.SupplierTitle ?? current.SupplierTitle;
                current.SupplierPrice = item.SupplierPrice ?? current.SupplierPrice;
                current.SupplierImageUrl = item.SupplierImageUrl ?? current.SupplierImageUrl;
                current.SupplierRating = item.SupplierRating ?? current.SupplierRating;
                current.SupplierReviews = item.SupplierReviews ?? current.SupplierReviews;
                current.SupplierFoundBy = item.SupplierFoundBy;
                current.ProposalReason ??= item.ProposalReason;
                current.EvidenceJson ??= item.EvidenceJson;
                current.ProposedByAgent ??= item.ProposedByAgent;
                AgentTaskService.EstimateProfit(current);
                current.Score = ResearchScoring.ProductScore(current, null);
                merged++;
            }
            else
            {
                existingCount++;
            }
        }

        Audit(key, "agent.products", new { agent = key.Name, created, merged, existing = existingCount, invalid = errors.Count });
        await _db.SaveChangesAsync(cancellationToken);
        return new AgentProposeResult(created, merged, existingCount, errors.Count, errors);
    }

    public async Task<IReadOnlyList<AgentTaskDto>> ClaimAsync(UserApiKey key, AgentClaimRequest request, CancellationToken cancellationToken)
    {
        var types = new List<AgentTaskType>();
        IReadOnlyList<string> requested = request.Types is { Count: > 0 } ? request.Types
            : key.Kind == ApiKeyKind.Extension ? ["terapeak"] : ["terapeak", "amazon_match"];
        foreach (var raw in requested)
        {
            var type = ParseType(raw) ?? throw new AppException(400, $"Loại việc không hỗ trợ: {raw}. Dùng terapeak, amazon_match hoặc import.", "validation_error");
            if (key.Kind == ApiKeyKind.Extension && type is not (AgentTaskType.Terapeak or AgentTaskType.Import))
            {
                throw new AppException(403, "Khóa extension chỉ nhận việc terapeak hoặc import.", "api_key_kind");
            }

            // Nhập kho cần extension trong Chrome của chính người bấm "Chọn" — agent (Muse / Grokbot) không làm.
            if (key.Kind != ApiKeyKind.Extension && type == AgentTaskType.Import)
            {
                throw new AppException(403, "Việc import chỉ dành cho extension.", "api_key_kind");
            }

            types.Add(type);
        }

        var tasks = await _tasks.ClaimAsync(key, types, request.Limit, cancellationToken);
        return tasks.Select(ToDto).ToList();
    }

    public async Task CompleteAsync(UserApiKey key, Guid id, AgentTaskResultRequest request, CancellationToken cancellationToken)
    {
        var task = await _tasks.GetLeasedAsync(key, id, null, cancellationToken);
        try
        {
            switch (task.Type)
            {
                case AgentTaskType.Terapeak:
                    await _tasks.CompleteTerapeakAsync(key, task, request.Terapeak ?? throw new AppException(400, "Thiếu kết quả terapeak.", "validation_error"), cancellationToken);
                    break;
                case AgentTaskType.AmazonMatch:
                    await _tasks.CompleteAmazonMatchAsync(key, task, request.Amazon ?? throw new AppException(400, "Thiếu kết quả amazon.", "validation_error"), cancellationToken);
                    break;
                case AgentTaskType.Import:
                    await _tasks.CompleteImportAsync(key, task, request.Import ?? throw new AppException(400, "Thiếu kết quả import.", "validation_error"), cancellationToken);
                    break;
            }
        }
        catch (DbUpdateConcurrencyException)
        {
            throw LostLease();
        }

        Audit(key, "agent.task", new { agent = key.Name, task = task.Id, type = task.Type.ToString(), status = "Done" });
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task FailAsync(UserApiKey key, Guid id, AgentFailRequest request, CancellationToken cancellationToken)
    {
        var task = await _tasks.GetLeasedAsync(key, id, null, cancellationToken);
        try
        {
            await _tasks.FailAsync(key, task, request.Error, request.Retryable, cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw LostLease();
        }
    }

    public async Task ReleaseAsync(UserApiKey key, Guid id, CancellationToken cancellationToken)
    {
        var task = await _tasks.GetLeasedAsync(key, id, null, cancellationToken);
        try
        {
            await _tasks.ReleaseAsync(task, cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw LostLease();
        }
    }

    // Việc vừa hết hạn giữ chỗ và bị trả về hàng / agent khác nhận ngay lúc này.
    private static AppException LostLease() =>
        new(409, "Việc này không còn do khóa của bạn giữ (hết hạn giữ chỗ hoặc đã xong).", "task_not_leased");

    public static string TaskTypeName(AgentTaskType type) => type switch
    {
        AgentTaskType.AmazonMatch => "amazon_match",
        AgentTaskType.Import => "import",
        _ => "terapeak"
    };

    public static AgentTaskType? ParseType(string? raw) => raw?.Trim().ToLowerInvariant() switch
    {
        "terapeak" => AgentTaskType.Terapeak,
        "amazon_match" or "amazonmatch" or "amazon" => AgentTaskType.AmazonMatch,
        "import" => AgentTaskType.Import,
        _ => null
    };

    public static AgentTaskDto ToDto(AgentTask task)
    {
        using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(task.PayloadJson) ? "{}" : task.PayloadJson);
        return new AgentTaskDto(task.Id, TaskTypeName(task.Type), task.Priority, task.LeaseUntil, task.Attempts, doc.RootElement.Clone());
    }

    private (TrendingItem? Item, string? Error) ToItem(AgentProductInput input, UserApiKey key)
    {
        var ebayId = input.EbayItemId?.Trim();
        if (ebayId is null || ebayId.Length is < 9 or > 20 || !ebayId.All(char.IsAsciiDigit)) return (null, "ebayItemId phải là mã listing eBay (chữ số) — bằng chứng sản phẩm bán được.");
        var reason = input.Reason?.Trim();
        if (reason is null || reason.Length < 10) return (null, "reason (lý do đề xuất) bắt buộc, ít nhất 10 ký tự.");
        var supplier = input.Supplier?.Trim().ToLowerInvariant() switch
        {
            "amazon" or "amazon.com" or "amazonus" or null => TrendingSupplier.AmazonUS,
            "walmart" => TrendingSupplier.Walmart,
            "aliexpress" or "ali" => TrendingSupplier.AliExpress,
            _ => (TrendingSupplier?)null
        };
        if (supplier is null) return (null, "supplier chỉ nhận amazon, walmart hoặc aliexpress.");
        var url = TrendingMapper.SafeSupplierUrl(input.SupplierUrl);
        if (input.SupplierUrl is not null && (url is null || !HostMatches(supplier.Value, url)))
        {
            return (null, "supplierUrl phải là link https đúng nhà cung cấp (amazon.com cho amazon, walmart.com cho walmart, aliexpress cho aliexpress).");
        }
        var asin = supplier == TrendingSupplier.AmazonUS ? TrendingMapper.ValidAsin(input.Asin) : null;
        if (supplier == TrendingSupplier.AmazonUS && input.Asin is not null && asin is null) return (null, "asin phải gồm 10 chữ/số.");
        if (asin is null && url is null) return (null, "Cần asin (Amazon) hoặc supplierUrl.");
        if (input.EbayPrice is < 0 or > 100_000 || input.SupplierPrice is < 0 or > 100_000) return (null, "Giá không hợp lệ.");
        if (input.EbaySold is < 0 or > 10_000_000) return (null, "ebaySold không hợp lệ.");
        if (input.EbaySoldWindowDays is not (null or 7 or 14 or 30 or 60 or 90)) return (null, "ebaySoldWindowDays chỉ 7, 14, 30, 60 hoặc 90.");
        string? evidence = null;
        if (input.Evidence is { ValueKind: not (JsonValueKind.Undefined or JsonValueKind.Null) } raw)
        {
            evidence = raw.GetRawText();
            if (evidence.Length > MaxEvidenceBytes) return (null, "evidence quá lớn (tối đa 8 KB).");
        }

        var supplierId = asin ?? TrendingMapper.Trim(SupplierIdFromUrl(url), 40);
        return (new TrendingItem
        {
            Supplier = supplier.Value,
            SupplierItemId = supplierId,
            SupplierUrl = url ?? (asin is null ? null : TrendingMapper.AmazonUrl(TrendingSupplier.AmazonUS, asin)),
            SupplierTitle = TrendingMapper.Trim(input.SupplierTitle, 500),
            SupplierPrice = input.SupplierPrice is { } sp ? Math.Round(sp, 2) : null,
            SupplierImageUrl = TrendingMapper.SafeImage(input.SupplierImageUrl),
            SupplierRating = input.Rating is >= 0 and <= 5 ? Math.Round(input.Rating.Value, 2) : null,
            SupplierReviews = input.Reviews is >= 0 ? input.Reviews : null,
            SupplierFoundBy = TrendingMapper.Trim(key.Name, 100),
            EbayItemId = ebayId,
            EbayUrl = TrendingMapper.EbayUrl(ebayId),
            EbayTitle = TrendingMapper.Trim(input.EbayTitle, 500),
            EbayPrice = input.EbayPrice is { } ep ? Math.Round(ep, 2) : null,
            EbayImageUrl = TrendingMapper.SafeImage(input.EbayImageUrl),
            EbaySeller = TrendingMapper.Trim(input.EbaySeller, 120),
            Sales = input.EbaySold,
            SalesWindowDays = input.EbaySold is null ? null : input.EbaySoldWindowDays,
            Origin = TrendingOrigin.Agent,
            ProposedByAgent = TrendingMapper.Trim(key.Name, 100),
            ProposedByApiKeyId = key.Id,
            ProposalReason = TrendingMapper.Trim(reason, 1000),
            EvidenceJson = evidence
        }, null);
    }

    private static bool HostMatches(TrendingSupplier supplier, string url)
    {
        var host = new Uri(url).Host.ToLowerInvariant();
        bool Is(string domain) => host == domain || host.EndsWith("." + domain, StringComparison.Ordinal);
        return supplier switch
        {
            TrendingSupplier.AmazonUS => Is("amazon.com"),
            TrendingSupplier.Walmart => Is("walmart.com"),
            TrendingSupplier.AliExpress => Is("aliexpress.com") || Is("aliexpress.us"),
            _ => false
        };
    }

    /// <summary>Keyword agent ghi kèm sản phẩm → nối vào kho (thêm nếu chưa có) để điểm keyword đi theo sản phẩm.</summary>
    private async Task<Dictionary<string, Guid>> LinkKeywordsAsync(UserApiKey key, IEnumerable<string?> raw, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var keywords = raw.Select(KeywordText.Normalize).Where(k => k is not null).Select(k => k!).Distinct(StringComparer.Ordinal).ToList();
        if (keywords.Count == 0) return new Dictionary<string, Guid>(StringComparer.Ordinal);
        var connection = await _db.GetZikConnectionAsync(cancellationToken);
        await _catalog.AddKeywordsAsync(keywords.Select(k => new KeywordCandidate(k, Detail: key.Name, Priority: 2)), ResearchKeywordSource.Agent,
            new ResearchAddContext(now, ApiKeyId: key.Id, AgentName: key.Name, Status: connection.AgentKeywordsNeedReview ? ResearchStatus.Proposed : ResearchStatus.Active),
            cancellationToken);
        return await _db.ResearchKeywords.Where(k => keywords.Contains(k.Keyword)).ToDictionaryAsync(k => k.Keyword, k => k.Id, StringComparer.Ordinal, cancellationToken);
    }

    private static string? SupplierIdFromUrl(string? url)
    {
        if (url is null) return null;
        var match = System.Text.RegularExpressions.Regex.Match(url, @"/(?:dp|gp/product)/([A-Z0-9]{10})|/ip/(?:[^/]+/)?(\d{5,})|/item/(\d{6,})", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (!match.Success) return null;
        return match.Groups[1].Success ? match.Groups[1].Value.ToUpperInvariant() : match.Groups[2].Success ? match.Groups[2].Value : match.Groups[3].Value;
    }

    private DateTimeOffset DayStart() => new(_time.GetUtcNow().UtcDateTime.Date, TimeSpan.Zero);

    private static string? Shorten(string? value, int max) => TrendingMapper.Trim(value?.Trim(), max);

    private void Audit(UserApiKey key, string action, object metadata) => _db.AuditLogs.Add(new AuditLog
    {
        Id = Guid.NewGuid(),
        ActorUserId = key.UserId,
        Action = action,
        EntityType = "AgentApiKey",
        EntityId = key.Id.ToString(),
        MetadataJson = JsonSerializer.Serialize(metadata)
    });
}

using System.Text.Json;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Trending.Research;

public record TerapeakResultInput(
    int? Sold,
    int? SoldListings,
    int? UnsoldListings,
    int? Sellers,
    decimal? AveragePrice,
    decimal? PriceChangePercent,
    decimal? AverageShipping,
    decimal? FreeShippingPercent,
    decimal? Revenue,
    int? ActiveListings,
    decimal? SellThroughPercent,
    IReadOnlyList<TerapeakListingInput>? Listings = null);

/// <summary>Một listing bán chạy 90 ngày trong bảng Terapeak (id eBay, tên, ảnh, số đã bán, giá bán trung bình).</summary>
public record TerapeakListingInput(string? ItemId, string? Title, string? ImageUrl, int? Sold, decimal? Price);

/// <summary>Kết quả việc nhập kho: id trả về từ /api/source-products/import (sourceProductId; nhận cả productId của sản phẩm kho).</summary>
public record ImportResultInput(Guid? SourceProductId, Guid? ProductId = null);

public record AmazonMatchInput(
    string? Asin,
    string? Url,
    string? Title,
    decimal? Price,
    string? ImageUrl,
    decimal? Rating,
    int? Reviews,
    bool? Prime);

/// <summary>
/// Hàng việc cho agent / extension: tạo việc (không trùng việc đang mở), nhận việc có giữ chỗ, ghi kết quả.
/// Kết quả là dữ liệu tra cứu (số Terapeak, nguồn Amazon) — ghi thẳng, không cần duyệt; agent không đổi trạng thái sản phẩm.
/// </summary>
public class AgentTaskService
{
    public static readonly TimeSpan Lease = TimeSpan.FromMinutes(20);
    public const int MaxAttempts = 3;
    public const int MaxOpenAmazonTasks = 2000;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly AppDbContext _db;
    private readonly TimeProvider _time;

    public AgentTaskService(AppDbContext db, TimeProvider time)
    {
        _db = db;
        _time = time;
    }

    private static readonly AgentTaskStatus[] Open = [AgentTaskStatus.Queued, AgentTaskStatus.Leased];

    public async Task<AgentTask?> EnsureTerapeakTaskAsync(ResearchKeyword keyword, int priority, Guid? requestedBy, CancellationToken cancellationToken)
    {
        if (await _db.AgentTasks.AnyAsync(t => t.Type == AgentTaskType.Terapeak && t.KeywordId == keyword.Id && Open.Contains(t.Status), cancellationToken)
            || _db.AgentTasks.Local.Any(t => t.Type == AgentTaskType.Terapeak && t.KeywordId == keyword.Id && Open.Contains(t.Status)))
        {
            return null;
        }

        var task = new AgentTask
        {
            Id = Guid.NewGuid(),
            Type = AgentTaskType.Terapeak,
            Priority = priority,
            KeywordId = keyword.Id,
            PayloadJson = JsonSerializer.Serialize(new { keyword = keyword.Keyword, marketplace = "EBAY-US", dayRange = 90 }, Json),
            CreatedAt = _time.GetUtcNow(),
            RequestedByUserId = requestedBy
        };
        _db.AgentTasks.Add(task);
        return task;
    }

    public async Task<AgentTask?> EnsureAmazonMatchTaskAsync(TrendingItem item, int priority, Guid? requestedBy, CancellationToken cancellationToken)
    {
        if (await _db.AgentTasks.AnyAsync(t => t.Type == AgentTaskType.AmazonMatch && t.TrendingItemId == item.Id && Open.Contains(t.Status), cancellationToken)
            || _db.AgentTasks.Local.Any(t => t.Type == AgentTaskType.AmazonMatch && t.TrendingItemId == item.Id && Open.Contains(t.Status)))
        {
            return null;
        }

        if (requestedBy is null
            && await _db.AgentTasks.CountAsync(t => t.Type == AgentTaskType.AmazonMatch && t.Status == AgentTaskStatus.Queued, cancellationToken) >= MaxOpenAmazonTasks)
        {
            return null; // hàng việc tự tạo đã đầy — agent chưa kịp làm thì không chất thêm
        }

        var task = new AgentTask
        {
            Id = Guid.NewGuid(),
            Type = AgentTaskType.AmazonMatch,
            Priority = priority,
            TrendingItemId = item.Id,
            KeywordId = item.ResearchKeywordId,
            PayloadJson = JsonSerializer.Serialize(new
            {
                ebayItemId = item.EbayItemId,
                ebayUrl = item.EbayUrl,
                title = item.EbayTitle,
                price = item.EbayPrice,
                upc = item.Upc,
                imageUrl = item.EbayImageUrl,
                keyword = item.OriginKeyword
            }, Json),
            CreatedAt = _time.GetUtcNow(),
            RequestedByUserId = requestedBy
        };
        _db.AgentTasks.Add(task);
        return task;
    }

    /// <summary>
    /// Việc nhập kho cho sản phẩm "Đã chọn" đã có link Amazon, chưa nhập: extension của <paramref name="requestedBy"/> nhận
    /// (người bấm Chọn — sản phẩm vào kho của team họ). Không trùng việc đang mở.
    /// </summary>
    public async Task<AgentTask?> EnsureImportTaskAsync(TrendingItem item, Guid? requestedBy, CancellationToken cancellationToken)
    {
        // Không có người chọn thì không có kho đích (sản phẩm trending dùng chung mọi team) → không xếp việc.
        // Walmart: walmart.com chặn truy cập từ VN → không giao extension; máy chủ tự nhập bằng dữ liệu ZIK (WalmartZikImporter, mỗi phút).
        if (requestedBy is null || item.Status != TrendingStatus.Shortlisted || item.SourceProductId is not null || item.SupplierItemId is null
            || item.Supplier != TrendingSupplier.AmazonUS)
        {
            return null;
        }

        if (await _db.AgentTasks.AnyAsync(t => t.Type == AgentTaskType.Import && t.TrendingItemId == item.Id && Open.Contains(t.Status), cancellationToken)
            || _db.AgentTasks.Local.Any(t => t.Type == AgentTaskType.Import && t.TrendingItemId == item.Id && Open.Contains(t.Status)))
        {
            return null;
        }

        var task = new AgentTask
        {
            Id = Guid.NewGuid(),
            Type = AgentTaskType.Import,
            Priority = 10,
            TrendingItemId = item.Id,
            KeywordId = item.ResearchKeywordId,
            PayloadJson = JsonSerializer.Serialize(new
            {
                // Dựng từ mã: link ZIK / agent có thể là amazon.com không www, smile.amazon.com… extension chỉ nhận www.amazon.com / www.walmart.com.
                url = ImportUrl(item),
                supplier = item.Supplier == TrendingSupplier.Walmart ? "Walmart" : "Amazon",
                supplierItemId = item.SupplierItemId,
                title = item.SupplierTitle ?? item.EbayTitle,
                ebayUrl = item.EbayUrl
            }, Json),
            CreatedAt = _time.GetUtcNow(),
            RequestedByUserId = requestedBy
        };
        _db.AgentTasks.Add(task);
        return task;
    }

    public static string ImportUrl(TrendingItem item) => item.Supplier == TrendingSupplier.Walmart
        ? TrendingMapper.WalmartUrl(item.SupplierItemId!)
        : TrendingMapper.AmazonUrl(TrendingSupplier.AmazonUS, item.SupplierItemId!);

    /// <summary>Bỏ chọn / đã nhập (tay hoặc tự gắn) → đóng mọi việc nhập kho đang mở của sản phẩm (việc đang giữ chỗ: lệnh báo xong của extension sẽ bị 409).</summary>
    public async Task CancelImportAsync(TrendingItem item, CancellationToken cancellationToken, string reason = "Đã bỏ chọn trước khi nhập.")
    {
        var now = _time.GetUtcNow();
        foreach (var task in await _db.AgentTasks.Where(t => t.Type == AgentTaskType.Import && t.TrendingItemId == item.Id && Open.Contains(t.Status)).ToListAsync(cancellationToken))
        {
            task.Status = AgentTaskStatus.Failed;
            task.Error = reason;
            task.CompletedAt = now;
            task.LeaseUntil = null;
            task.Version = Guid.NewGuid();
        }
    }

    /// <summary>
    /// Extension đã nhập: sản phẩm nguồn phải thuộc team của khóa. Dòng trending chưa được tự gắn (mã trang khác mã ZIK, vd. biến thể)
    /// thì gắn theo việc này — người bấm "Chọn" đã quyết định nhập.
    /// </summary>
    public async Task CompleteImportAsync(UserApiKey key, AgentTask task, ImportResultInput input, CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow();
        if (input.SourceProductId is null && input.ProductId is null)
        {
            throw new AppException(400, "Thiếu sourceProductId của sản phẩm vừa nhập.", "validation_error");
        }

        // Nhận cả id sản phẩm nguồn lẫn id sản phẩm kho (Product.SourceProductId trỏ về nguồn).
        var source = await _db.SourceProducts.FirstOrDefaultAsync(s => s.TeamId == key.TeamId
                && (s.Id == input.SourceProductId || _db.Products.Any(p => p.Id == input.ProductId && p.SourceProductId == s.Id)), cancellationToken)
            ?? throw new AppException(404, "Không thấy sản phẩm nguồn vừa nhập trong team của khóa này.", "not_found");
        using (var payload = JsonDocument.Parse(string.IsNullOrWhiteSpace(task.PayloadJson) ? "{}" : task.PayloadJson))
        {
            var expected = payload.RootElement.TryGetProperty("supplier", out var s) ? s.GetString() : null;
            if (expected is not null && !string.Equals(expected, source.Source, StringComparison.OrdinalIgnoreCase))
            {
                throw new AppException(400, $"Sản phẩm vừa nhập là nguồn {source.Source}, việc này cần {expected}.", "validation_error");
            }
        }

        var item = await _db.TrendingItems.FirstOrDefaultAsync(i => i.Id == task.TrendingItemId, cancellationToken);
        // Chỉ gắn khi người dùng vẫn đang "Chọn" sản phẩm này (bỏ chọn giữa chừng thì không tự đổi trạng thái).
        if (item is not null && item.Status == TrendingStatus.Shortlisted)
        {
            item.Status = TrendingStatus.Imported;
            item.SourceProductId = source.Id;
            item.StatusChangedAt = now;
            item.StatusChangedByUserId = task.RequestedByUserId ?? key.UserId;
        }

        Finish(task, key, now);
        await _db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Trả việc quá hạn giữ chỗ về hàng (hoặc dừng khi đã thử đủ lần), rồi giữ chỗ tối đa <paramref name="limit"/> việc.</summary>
    public async Task<IReadOnlyList<AgentTask>> ClaimAsync(UserApiKey key, IReadOnlyCollection<AgentTaskType> types, int limit, CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow();
        await ReleaseExpiredAsync(now, cancellationToken);
        var take = Math.Clamp(limit, 1, 50);
        var tasks = await _db.AgentTasks
            .Where(t => t.Status == AgentTaskStatus.Queued && types.Contains(t.Type)
                // Việc nhập kho chỉ cho extension của người đã bấm "Chọn" (sản phẩm vào kho team của họ), và chỉ khi dòng vẫn đang "Chọn", chưa nhập.
                && (t.Type != AgentTaskType.Import || (t.RequestedByUserId == key.UserId
                    && _db.TrendingItems.Any(i => i.Id == t.TrendingItemId && i.Status == TrendingStatus.Shortlisted && i.SourceProductId == null))))
            .OrderByDescending(t => t.Priority).ThenBy(t => t.CreatedAt)
            .Take(take)
            .ToListAsync(cancellationToken);
        foreach (var task in tasks)
        {
            task.Status = AgentTaskStatus.Leased;
            task.LeaseUntil = now + Lease;
            task.LeasedByApiKeyId = key.Id;
            task.LeasedBy = TrendingMapper.Trim(key.Name, 100);
            task.Attempts++;
            task.Version = Guid.NewGuid();
        }

        // Hai agent nhận cùng lúc: khóa Version làm lệnh của người đến sau hỏng ở đúng các việc trùng → bỏ các việc đó, giữ phần còn lại.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                await _db.SaveChangesAsync(cancellationToken);
                return tasks;
            }
            catch (DbUpdateConcurrencyException ex)
            {
                foreach (var entry in ex.Entries)
                {
                    if (entry.Entity is AgentTask lost) tasks.Remove(lost);
                    entry.State = EntityState.Detached;
                }
            }
        }

        return [];
    }

    public async Task ReleaseExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var expired = await _db.AgentTasks.Where(t => t.Status == AgentTaskStatus.Leased && t.LeaseUntil < now).ToListAsync(cancellationToken);
        foreach (var task in expired)
        {
            task.Status = task.Attempts >= MaxAttempts ? AgentTaskStatus.Failed : AgentTaskStatus.Queued;
            if (task.Status == AgentTaskStatus.Failed)
            {
                task.Error ??= "Hết lượt thử: agent nhận việc mà không trả kết quả.";
                task.CompletedAt = now;
            }

            task.LeaseUntil = null;
            task.Version = Guid.NewGuid();
        }

        if (expired.Count == 0) return;
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            // Agent khác vừa trả kết quả / lượt khác vừa trả hàng — bỏ qua, lượt sau dọn tiếp.
            foreach (var entry in ex.Entries) entry.State = EntityState.Detached;
        }
    }

    public async Task<AgentTask> GetLeasedAsync(UserApiKey key, Guid id, AgentTaskType? type, CancellationToken cancellationToken)
    {
        var task = await _db.AgentTasks.FirstOrDefaultAsync(t => t.Id == id, cancellationToken)
            ?? throw new AppException(404, "Không tìm thấy việc.", "not_found");
        if (task.Status != AgentTaskStatus.Leased || task.LeasedByApiKeyId != key.Id)
        {
            throw new AppException(409, "Việc này không còn do khóa của bạn giữ (hết hạn giữ chỗ hoặc đã xong).", "task_not_leased");
        }

        if (type is not null && task.Type != type)
        {
            throw new AppException(400, $"Việc này là loại {task.Type}, không phải {type}.", "validation_error");
        }

        return task;
    }

    public async Task CompleteTerapeakAsync(UserApiKey key, AgentTask task, TerapeakResultInput input, CancellationToken cancellationToken)
    {
        Validate(input);
        var keyword = await _db.ResearchKeywords.FirstOrDefaultAsync(k => k.Id == task.KeywordId, cancellationToken);
        var now = _time.GetUtcNow();
        if (keyword is not null)
        {
            keyword.TerapeakPreviousSold = keyword.TerapeakSold;
            keyword.TerapeakAt = now;
            keyword.TerapeakSold = input.Sold;
            keyword.TerapeakSoldListings = input.SoldListings;
            keyword.TerapeakUnsoldListings = input.UnsoldListings;
            keyword.TerapeakSellers = input.Sellers;
            keyword.TerapeakAveragePrice = Money(input.AveragePrice);
            keyword.TerapeakPriceChangePercent = Percent(input.PriceChangePercent, -1000, 100_000);
            keyword.TerapeakAverageShipping = Money(input.AverageShipping);
            keyword.TerapeakFreeShippingPercent = Percent(input.FreeShippingPercent, 0, 100);
            keyword.TerapeakRevenue = Money(input.Revenue);
            keyword.TerapeakActiveListings = input.ActiveListings;
            keyword.TerapeakSellThroughPercent = Percent(input.SellThroughPercent, 0, 100)
                ?? ResearchScoring.SellThrough(input.SoldListings, input.UnsoldListings);
            ResearchRunner.ApplyKeywordScore(keyword, now);
            _db.ResearchRuns.Add(new ResearchRun
            {
                Id = Guid.NewGuid(),
                Source = ResearchRunSource.Terapeak,
                KeywordId = keyword.Id,
                RanAt = now,
                Day = DateOnly.FromDateTime(now.UtcDateTime),
                Sales = input.Sold,
                ListingsWithSales = input.SoldListings,
                TotalListings = input.ActiveListings,
                Sellers = input.Sellers,
                AveragePrice = keyword.TerapeakAveragePrice,
                SellThroughPercent = keyword.TerapeakSellThroughPercent,
                Revenue = keyword.TerapeakRevenue,
                Score = keyword.Score,
                ReportedBy = TrendingMapper.Trim(key.Name, 100)
            });

            // Listing bán chạy 90 ngày của keyword → sản phẩm trending (máy chủ tìm hàng Amazon / Walmart sau).
            await SaveTerapeakListingsAsync(keyword, input.Listings, now, cancellationToken);

            // Điểm keyword đổi → điểm sản phẩm của keyword đổi theo.
            var items = await _db.TrendingItems.Where(i => i.ResearchKeywordId == keyword.Id).OrderByDescending(i => i.LastSeenAt).Take(200).ToListAsync(cancellationToken);
            foreach (var item in items) item.Score = ResearchScoring.ProductScore(item, keyword.Score);
        }

        Finish(task, key, now);
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<TrendingItem?> CompleteAmazonMatchAsync(UserApiKey key, AgentTask task, AmazonMatchInput input, CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow();
        var asin = TrendingMapper.ValidAsin(input.Asin) ?? TrendingMapper.ValidAsin(AsinFromUrl(input.Url));
        var item = await _db.TrendingItems.FirstOrDefaultAsync(i => i.Id == task.TrendingItemId, cancellationToken);
        if (asin is null)
        {
            // Agent không tìm được hàng Amazon tương ứng — việc vẫn xong, ghi lý do.
            task.Error = "Agent không tìm thấy hàng Amazon tương ứng.";
            Finish(task, key, now);
            await _db.SaveChangesAsync(cancellationToken);
            return item;
        }

        if (input.Price is < 0 or > 100_000) throw new AppException(400, "Giá Amazon không hợp lệ.", "validation_error");
        if (item is not null
            && await SupplierMatch.ApplyAmazonAsync(_db, item,
                new AmazonFound(asin, input.Title, Money(input.Price), input.ImageUrl, input.Rating, input.Reviews, input.Prime, null),
                key.Name, now, cancellationToken)
            && item.Status == TrendingStatus.Shortlisted)
        {
            await EnsureImportTaskAsync(item, item.StatusChangedByUserId, cancellationToken);
        }

        Finish(task, key, now);
        await _db.SaveChangesAsync(cancellationToken);
        return item;
    }

    public const int TerapeakListingsPerKeyword = 30;

    private async Task SaveTerapeakListingsAsync(ResearchKeyword keyword, IReadOnlyList<TerapeakListingInput>? listings, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (listings is not { Count: > 0 }) return;
        var connection = await _db.GetZikConnectionAsync(cancellationToken);
        var seen = listings
            .Where(l => l.ItemId is { Length: > 0 and <= 20 } id && id.All(char.IsAsciiDigit)
                && l.Sold >= connection.ResearchMinItemSales && l.Price >= connection.ResearchMinPrice && l.Price <= connection.ResearchMaxPrice)
            .GroupBy(l => l.ItemId!).Select(g => g.First())
            .OrderByDescending(l => l.Sold)
            .Take(TerapeakListingsPerKeyword)
            .Select(l => TrendingMapper.FromTerapeak(l, keyword))
            .ToList();
        if (seen.Count == 0) return;
        await new TrendingItemStore(_db).UpsertAsync(seen, now, new TrendingUpsertTally(), keyword.Score, cancellationToken);
    }

    /// <summary>Trả việc chưa làm về hàng mà không tính lần thử (agent bị eBay chặn / đăng xuất — không phải lỗi của việc).</summary>
    public async Task ReleaseAsync(AgentTask task, CancellationToken cancellationToken)
    {
        task.Status = AgentTaskStatus.Queued;
        task.Attempts = Math.Max(0, task.Attempts - 1);
        task.LeaseUntil = null;
        task.Version = Guid.NewGuid();
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task FailAsync(UserApiKey key, AgentTask task, string? error, bool retryable, CancellationToken cancellationToken)
    {
        task.Error = TrendingMapper.Trim(error, 500) ?? "Agent báo lỗi không rõ lý do.";
        task.LeaseUntil = null;
        task.Version = Guid.NewGuid();
        task.Status = retryable && task.Attempts < MaxAttempts ? AgentTaskStatus.Queued : AgentTaskStatus.Failed;
        task.CompletedBy = TrendingMapper.Trim(key.Name, 100);
        if (task.Status == AgentTaskStatus.Failed) task.CompletedAt = _time.GetUtcNow();
        await _db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Lãi ước tính khi chưa có số của ZIK: giá eBay trừ phí eBay ~13,25% + $0,30 trừ giá nguồn.</summary>
    public static void EstimateProfit(TrendingItem item)
    {
        if (item.Profit is not null || item.EbayPrice is not { } sell || item.SupplierPrice is not { } cost || cost <= 0) return;
        var profit = Math.Round(sell * 0.8675m - 0.30m - cost, 2);
        item.Profit = profit;
        item.RoiPercent = Math.Round(profit / cost * 100, 2);
    }

    private static void Finish(AgentTask task, UserApiKey key, DateTimeOffset now)
    {
        task.Version = Guid.NewGuid();
        task.Status = AgentTaskStatus.Done;
        task.CompletedAt = now;
        task.CompletedBy = TrendingMapper.Trim(key.Name, 100);
        task.LeaseUntil = null;
    }

    private static void Validate(TerapeakResultInput input)
    {
        var errors = new Dictionary<string, string[]>();
        if (input.Sold is null or < 0 or > 100_000_000) errors["sold"] = ["sold (số món bán 90 ngày) bắt buộc, 0–100.000.000."];
        if (input.SoldListings is < 0 || input.UnsoldListings is < 0 || input.Sellers is < 0 || input.ActiveListings is < 0)
        {
            errors["counts"] = ["Các số đếm không được âm."];
        }

        if (input.AveragePrice is < 0 or > 1_000_000) errors["averagePrice"] = ["Giá trung bình không hợp lệ."];
        if (input.Listings is { Count: > 200 }) errors["listings"] = ["Tối đa 200 listing mỗi lần."];
        if (errors.Count > 0) throw new AppException(400, "Kết quả Terapeak không hợp lệ.", "validation_error", errors);
    }

    private static decimal? Money(decimal? value) => value is >= 0 and < 100_000_000 ? Math.Round(value.Value, 2) : null;

    private static decimal? Percent(decimal? value, decimal min, decimal max) => value is { } v && v >= min && v <= max ? Math.Round(v, 2) : null;

    private static string? AsinFromUrl(string? url)
    {
        if (url is null) return null;
        var match = System.Text.RegularExpressions.Regex.Match(url, @"/(?:dp|gp/product)/([A-Z0-9]{10})", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return match.Success ? match.Groups[1].Value : null;
    }
}

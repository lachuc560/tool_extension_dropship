using EbayManager.Api.Integrations.Zik;

namespace EbayManager.Api.Tests;

/// <summary>ZIK giả cho test tích hợp: dữ liệu đặt sẵn từng test, ghi lại lệnh quét.</summary>
public class FakeZikClient : IZikClient
{
    public bool Configured { get; set; } = true;
    public ZikLimits Limits { get; set; } = new(9, 10, false);
    public List<ZikTrendingProduct> Trending { get; } = [];
    public int TrendingSkipped { get; set; }
    public List<ZikAutopilotScan> Scans { get; } = [];
    public Dictionary<long, List<ZikAutopilotRow>> ScanRows { get; } = [];
    public List<(ZikAutopilotFilters Filters, string Name)> StartedScans { get; } = [];
    public List<(long ScanId, int Start)> PageRequests { get; } = [];
    public ZikException? Fail { get; set; }
    /// <summary>Giả ZIK nhận lệnh quét rồi lỗi khi đọc lại danh sách lượt.</summary>
    public bool FailScanListAfterStart { get; set; }
    public int EnsureSessionCalls { get; private set; }
    public Dictionary<string, ZikKeywordResearch> KeywordResults { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, ZikSellerResearch> SellerResults { get; } = new(StringComparer.Ordinal);
    public List<string> KeywordRequests { get; } = [];
    /// <summary>Chạy trước mỗi lệnh Category Research (vd. đẩy đồng hồ giả để giả ZIK chậm).</summary>
    public Action<string>? BeforeKeyword { get; set; }
    public List<string> SellerRequests { get; } = [];
    /// <summary>Lỗi riêng cho một keyword (vd. bad_response) — các keyword khác vẫn chạy.</summary>
    public Dictionary<string, ZikException> KeywordFailures { get; } = new(StringComparer.Ordinal);
    public List<ZikNiche> Niches { get; } = [];
    public List<ZikTrendingSeller> HotSellers { get; } = [];
    public List<ZikUpcomingEvent> Events { get; } = [];
    public List<ZikWeeklyBestSeller> Weekly { get; } = [];
    public Func<DateTimeOffset> Clock { get; set; } = () => DateTimeOffset.UtcNow;
    /// <summary>Trang Product Explorer theo danh mục: phần tử i là trang i+1.</summary>
    public Dictionary<string, List<List<ZikExplorerItem>>> ExplorerPages { get; } = new(StringComparer.Ordinal);
    public List<(ZikExplorerQuery Query, int Page)> ExplorerRequests { get; } = [];
    /// <summary>Danh mục Explorer luôn lỗi (vd. http_error) — các danh mục khác vẫn chạy.</summary>
    public Dictionary<string, ZikException> ExplorerFailures { get; } = new(StringComparer.Ordinal);
    public List<ZikBestSellingItem> BestSelling { get; } = [];
    public Dictionary<string, ZikAmazonMatch> AmazonMatches { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, ZikAmazonMatch> WalmartMatches { get; } = new(StringComparer.Ordinal);
    public List<string> WalmartRequests { get; } = [];
    public ZikException? WalmartFailure { get; set; }
    public ZikException? AmazonFailure { get; set; }
    public List<string> AmazonRequests { get; } = [];
    /// <summary>Lượt theo công cụ (vd. "EbayPe"); thiếu thì dùng <see cref="Limits"/>.</summary>
    public Dictionary<string, Queue<ZikLimits>> ToolLimits { get; } = new(StringComparer.Ordinal);

    public bool IsConfigured => Configured;

    /// <summary>Mỗi lệnh nhường luồng trước khi trả (giả mạng thật) — để các luồng kéo kho chạy xen nhau thật trong test song song.</summary>
    public bool YieldEachCall { get; set; }

    public void Reset()
    {
        Configured = true;
        Limits = new(9, 10, false);
        Trending.Clear();
        TrendingSkipped = 0;
        Scans.Clear();
        ScanRows.Clear();
        StartedScans.Clear();
        PageRequests.Clear();
        Fail = null;
        FailScanListAfterStart = false;
        EnsureSessionCalls = 0;
        KeywordResults.Clear();
        SellerResults.Clear();
        KeywordRequests.Clear();
        BeforeKeyword = null;
        SellerRequests.Clear();
        KeywordFailures.Clear();
        Niches.Clear();
        HotSellers.Clear();
        Events.Clear();
        Weekly.Clear();
        ExplorerPages.Clear();
        ExplorerRequests.Clear();
        ExplorerFailures.Clear();
        BestSelling.Clear();
        AmazonMatches.Clear();
        AmazonRequests.Clear();
        WalmartMatches.Clear();
        WalmartRequests.Clear();
        WalmartFailure = null;
        AmazonFailure = null;
        YieldEachCall = false;
        ToolLimits.Clear();
    }

    public Task<IReadOnlyList<ZikExplorerItem>> ExploreProductsAsync(ZikExplorerQuery query, int page, CancellationToken cancellationToken) => Run(() =>
    {
        lock (ExplorerRequests) ExplorerRequests.Add((query, page));
        if (!query.WalmartOnly && ExplorerFailures.TryGetValue(query.Category ?? "", out var failure)) throw failure;
        // "danh mục@giá từ" cho một khoảng giá; không có thì dùng "danh mục" cho mọi khoảng giá.
        var key = (query.WalmartOnly ? "WAL:" : "") + (query.Category ?? "");
        var pages = ExplorerPages.GetValueOrDefault($"{key}@{query.PriceMin:0.##}") ?? ExplorerPages.GetValueOrDefault(key) ?? [];
        return (IReadOnlyList<ZikExplorerItem>)(page <= pages.Count ? pages[page - 1] : []);
    });

    public Task<IReadOnlyList<ZikBestSellingItem>> GetBestSellingItemsAsync(CancellationToken cancellationToken) =>
        Run(() => (IReadOnlyList<ZikBestSellingItem>)BestSelling.ToList());

    public Task<ZikAmazonMatch?> FindAmazonMatchAsync(string ebayItemId, decimal ebayPrice, CancellationToken cancellationToken) => Run(() =>
    {
        lock (AmazonRequests) AmazonRequests.Add(ebayItemId);
        if (AmazonFailure is not null) throw AmazonFailure;
        return AmazonMatches.GetValueOrDefault(ebayItemId);
    });

    public Task<ZikAmazonMatch?> FindWalmartMatchAsync(string ebayItemId, CancellationToken cancellationToken) => Run(() =>
    {
        lock (WalmartRequests) WalmartRequests.Add(ebayItemId);
        if (WalmartFailure is not null) throw WalmartFailure;
        return WalmartMatches.GetValueOrDefault(ebayItemId);
    });

    public static ZikExplorerItem Explorer(string itemId, int sales30, decimal price, string seller = "dropper", string? title = null) =>
        new(itemId, title ?? $"Explorer item {itemId}", price, seller, null, null, sales30 / 4, sales30 / 2, sales30, sales30 * price, true, false, false);

    public Task<ZikKeywordResearch> GetKeywordResearchAsync(string keyword, CancellationToken cancellationToken) => Run(() =>
    {
        KeywordRequests.Add(keyword);
        BeforeKeyword?.Invoke(keyword);
        if (KeywordFailures.TryGetValue(keyword, out var failure)) throw failure;
        return KeywordResults.TryGetValue(keyword, out var result) ? result : new ZikKeywordResearch(0, 0, 0, 0, null, []);
    });

    public Task<ZikSellerResearch> GetSellerResearchAsync(string sellerName, CancellationToken cancellationToken) => Run(() =>
    {
        SellerRequests.Add(sellerName);
        return SellerResults.TryGetValue(sellerName, out var result)
            ? result
            : new ZikSellerResearch(sellerName, 0, 0, 0, 0, null, null, null, false, false, false, []);
    });

    public Task<IReadOnlyList<ZikNiche>> GetTrendingNichesAsync(CancellationToken cancellationToken) => Run<IReadOnlyList<ZikNiche>>(() => Niches.ToList());

    public Task<IReadOnlyList<ZikTrendingSeller>> GetTrendingSellersAsync(CancellationToken cancellationToken) => Run<IReadOnlyList<ZikTrendingSeller>>(() => HotSellers.ToList());

    public Task<IReadOnlyList<ZikUpcomingEvent>> GetUpcomingEventsAsync(CancellationToken cancellationToken) => Run<IReadOnlyList<ZikUpcomingEvent>>(() => Events.ToList());

    public Task<IReadOnlyList<ZikWeeklyBestSeller>> GetWeeklyBestSellersAsync(CancellationToken cancellationToken) => Run<IReadOnlyList<ZikWeeklyBestSeller>>(() => Weekly.ToList());

    /// <summary>Kết quả Category Research giả: <paramref name="listings"/> = (itemId, sales, price, seller, title).</summary>
    public static ZikKeywordResearch Research(long totalListings, decimal avgPrice, params (string Id, int Sales, decimal Price, string Seller, string Title)[] listings) =>
        new(listings.Sum(l => l.Sales), listings.Count(l => l.Sales > 0), listings.Length, totalListings, avgPrice,
            listings.Select(l => new ZikResearchListing(l.Id, l.Title, l.Price, l.Sales, l.Seller, $"https://i.ebayimg.com/{l.Id}.jpg", null, "177006", false, false, false)).ToList());

    public Task<ZikLimits> GetLimitsAsync(string tool, CancellationToken cancellationToken) =>
        Run(() => ToolLimits.TryGetValue(tool, out var queue) && queue.Count > 0 ? (queue.Count > 1 ? queue.Dequeue() : queue.Peek()) : Limits);

    public Task<ZikTrendingResult> GetTrendingProductsAsync(string sourceProduct, CancellationToken cancellationToken) =>
        Run(() => new ZikTrendingResult(Trending.ToList(), TrendingSkipped));

    public Task<IReadOnlyList<ZikAutopilotScan>> GetAutopilotScansAsync(CancellationToken cancellationToken) =>
        Run<IReadOnlyList<ZikAutopilotScan>>(() => FailScanListAfterStart && StartedScans.Count > 0
            ? throw new ZikException("http_error", "ZIK trả lỗi 502 ở AutoPilot/LoadScans.")
            : Scans.ToList());

    public Task<ZikAutopilotPage> GetAutopilotScanPageAsync(long scanId, int start, int length, CancellationToken cancellationToken) => Run(() =>
    {
        PageRequests.Add((scanId, start));
        var rows = ScanRows.TryGetValue(scanId, out var all) ? all : [];
        return new ZikAutopilotPage(rows.Skip(start).Take(length).ToList(), rows.Count, 0);
    });

    public Task StartAutopilotScanAsync(ZikAutopilotFilters filters, string name, CancellationToken cancellationToken) => Run(() =>
    {
        StartedScans.Add((filters, name));
        Scans.Add(new ZikAutopilotScan(900000 + StartedScans.Count, name, filters.Supplier, 0, filters.SaleRange, Clock(), false));
        return true;
    });

    public Task EnsureSessionAsync(CancellationToken cancellationToken) => Run(() => EnsureSessionCalls++);

    private Task<T> Run<T>(Func<T> action) => YieldEachCall ? RunYieldingAsync(action) : RunNow(action);

    private async Task<T> RunYieldingAsync<T>(Func<T> action)
    {
        await Task.Yield();
        return await RunNow(action);
    }

    private Task<T> RunNow<T>(Func<T> action)
    {
        if (!Configured) throw new ZikException("not_configured", "Chưa cấu hình ZIK.");
        if (Fail is not null) throw Fail;
        return Task.FromResult(action());
    }

    public static ZikTrendingProduct Product(string itemId, string asin = "B0TEST0001", decimal price = 20m, int sales = 5) =>
        new(itemId, asin, $"Trending item {itemId}", price, 4.5m, sales, sales * 10, "seller1", $"https://i.ebayimg.com/{itemId}.jpg", true);

    public static ZikAutopilotRow Row(long scanId, string ebayId, string supplier = "US", string asin = "B0AUTO0001", decimal supplierPrice = 29.97m) =>
        new(scanId, ebayId, $"https://www.ebay.com/itm/{ebayId}", $"eBay title {ebayId}", 39.99m, $"https://i.ebayimg.com/{ebayId}.jpg",
            supplier, supplier == "US" ? asin : null, supplier == "US" ? $"https://www.amazon.com/dp/{asin}" : "https://www.walmart.com/ip/Thing/123456789",
            $"Supplier title {ebayId}", supplierPrice, "https://m.media-amazon.com/x.jpg", 42, 10, 4.12m, 13.75m, 600m, 70m);
}

using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace EbayManager.Api.Integrations.Zik;

/// <summary>
/// Gọi API JSON nội bộ của ZIK Analytics (api.zikanalytics.com) bằng tài khoản trả phí của Minsu — Minsu chấp nhận rủi ro
/// điều khoản ZIK (2026-10-10). Một instance cho một lượt việc (typed HttpClient): phiên đọc từ IZikSessionStore lúc gọi đầu,
/// cookie tự quản (handler UseCookies=false) để lưu được qua khởi động lại. Không bao giờ log token, cookie, mật khẩu hay body đăng nhập.
/// </summary>
public class ZikClient : IZikClient
{
    private const string AppOrigin = "https://app.zikanalytics.com";
    private const string BrowserUserAgent = "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/128.0.0.0 Safari/537.36";
    private static readonly TimeSpan ExpirySafety = TimeSpan.FromMinutes(10);

    // ZIK chỉ giữ một phiên: hai job của máy chủ cùng đăng nhập thì job sau đá job trước (job trước tưởng bị người khác chiếm).
    // Mọi job chạy trong cùng tiến trình API → khóa tĩnh đủ để chỉ một job đăng nhập/gia hạn mỗi lúc.
    private static readonly SemaphoreSlim LoginGate = new(1, 1);

    private readonly HttpClient _http;
    private readonly ZikOptions _options;
    private readonly IZikSessionStore _store;
    private readonly ZikPacer _pacer;
    private readonly ILogger<ZikClient> _logger;
    private readonly TimeProvider _time;
    private readonly Uri _baseUri;
    private ZikSession? _session;
    private Dictionary<string, string> _cookies = new(StringComparer.Ordinal);
    private bool _loggedInThisRun; // vừa đăng nhập mà vẫn 401 → lỗi thật (không phải bị chiếm phiên), không đăng nhập thêm

    public ZikClient(HttpClient http, IOptions<ZikOptions> options, IZikSessionStore store, ZikPacer pacer, ILogger<ZikClient> logger, TimeProvider time)
    {
        _http = http;
        _options = options.Value;
        _store = store;
        _pacer = pacer;
        _logger = logger;
        _time = time;
        _baseUri = new Uri(_options.BaseUrl.EndsWith('/') ? _options.BaseUrl : _options.BaseUrl + "/");
        _http.Timeout = TimeSpan.FromSeconds(60);
    }

    public bool IsConfigured => _options.IsConfigured;

    public async Task<ZikLimits> GetLimitsAsync(string tool, CancellationToken cancellationToken)
    {
        using var doc = await SendAsync(HttpMethod.Get, $"user/limits?tool={Uri.EscapeDataString(tool)}", null, cancellationToken);
        var result = Result(doc, "user/limits");
        return new ZikLimits(
            ZikJson.Int(result, "scansLeft") ?? 0,
            ZikJson.Int(result, "limit") ?? 0,
            ZikJson.Bool(result, "limitReached"));
    }

    public async Task<ZikTrendingResult> GetTrendingProductsAsync(string sourceProduct, CancellationToken cancellationToken)
    {
        var path = "DashboardInsight/TrendingProducts?selling=ebay.com&businessModel=dropshipping"
            + $"&sourceProduct={Uri.EscapeDataString(sourceProduct)}&productSource=none";
        using var doc = await SendAsync(HttpMethod.Get, path, null, cancellationToken);
        var items = new List<ZikTrendingProduct>();
        var skipped = 0;
        foreach (var row in ZikJson.Array(Result(doc, "TrendingProducts")))
        {
            var itemId = ZikJson.Str(row, "itemId");
            if (itemId is null || !itemId.All(char.IsAsciiDigit))
            {
                skipped++;
                continue;
            }

            items.Add(new ZikTrendingProduct(
                itemId,
                ZikJson.Str(row, "asin"),
                ZikJson.Str(row, "title"),
                ZikJson.Dec(row, "price"),
                ZikJson.Dec(row, "profit"),
                ZikJson.Int(row, "sales"),
                ZikJson.Int(row, "totalSold"),
                ZikJson.Str(row, "seller"),
                ZikJson.Str(row, "image"),
                ZikJson.Bool(row, "isFire")));
        }

        return new ZikTrendingResult(items, skipped);
    }

    public async Task<IReadOnlyList<ZikAutopilotScan>> GetAutopilotScansAsync(CancellationToken cancellationToken)
    {
        using var doc = await SendAsync(HttpMethod.Get, "AutoPilot/LoadScans", null, cancellationToken);
        var scans = new List<ZikAutopilotScan>();
        foreach (var row in ZikJson.Array(Result(doc, "LoadScans")))
        {
            var id = ZikJson.Long(row, "autoScanId");
            if (id is null || ZikJson.Bool(row, "isDeleted")) continue;
            scans.Add(new ZikAutopilotScan(
                id.Value,
                ZikJson.Str(row, "name") ?? $"Lượt {id}",
                ZikJson.Str(row, "supplier") ?? string.Empty,
                ZikJson.Int(row, "itemFound") ?? 0,
                ZikJson.Int(row, "dateRange") ?? 30,
                ZikJson.Date(row, "dateCreated") ?? _time.GetUtcNow(),
                ZikJson.Bool(row, "status")));
        }

        return scans;
    }

    public async Task<ZikAutopilotPage> GetAutopilotScanPageAsync(long scanId, int start, int length, CancellationToken cancellationToken)
    {
        var body = new { autoScanId = scanId, start, length, sortColumn = "Sales", sortColumnDir = "desc" };
        using var doc = await SendAsync(HttpMethod.Post, "AutoPilot/loadScan", body, cancellationToken);
        var result = Result(doc, "loadScan");
        var rows = new List<ZikAutopilotRow>();
        var skipped = 0;
        var array = result.ValueKind == JsonValueKind.Object && result.TryGetProperty("scanResult", out var scanResult) ? scanResult : default;
        foreach (var row in ZikJson.Array(array))
        {
            var ebayId = ZikJson.Str(row, "ebayId");
            if (ebayId is null || !ebayId.All(char.IsAsciiDigit) || ZikJson.Bool(row, "isDeleted"))
            {
                skipped++;
                continue;
            }

            rows.Add(new ZikAutopilotRow(
                ZikJson.Long(row, "autoScanId") ?? scanId,
                ebayId,
                ZikJson.Str(row, "ebayLink"),
                ZikJson.Str(row, "ebayTitle"),
                ZikJson.Dec(row, "ebayPrice"),
                ZikJson.Str(row, "ebayImage"),
                ZikJson.Str(row, "supplier") ?? string.Empty,
                ZikJson.Str(row, "asin"),
                NullIfBareDp(ZikJson.Str(row, "supplierLink")),
                ZikJson.Str(row, "suppliertitle"),
                ZikJson.Dec(row, "supplierPrice"),
                ZikJson.Str(row, "supplierImage"),
                ZikJson.Int(row, "sales"),
                ZikJson.Int(row, "compition"),
                ZikJson.Dec(row, "profit"),
                ZikJson.Dec(row, "roi"),
                ZikJson.Dec(row, "sellthrough"),
                ZikJson.Dec(row, "sucessRate")));
        }

        var total = ZikJson.Int(result, "recordsTotal") ?? rows.Count + skipped;
        return new ZikAutopilotPage(rows, total, skipped);
    }

    public async Task StartAutopilotScanAsync(ZikAutopilotFilters filters, string name, CancellationToken cancellationToken)
    {
        using var doc = await SendAsync(HttpMethod.Post, "AutoPilot/StartScan", filters.ToRequestBody(name), cancellationToken);
        _ = doc;
    }

    private const string InsightQuery = "selling=ebay.com&businessModel=dropshipping&sourceProduct=amazon.com&productSource=none&nichesLocation=US";

    public async Task<ZikKeywordResearch> GetKeywordResearchAsync(string keyword, CancellationToken cancellationToken)
    {
        // Đúng body trang Category Research gửi (chụp 2026-10-11); không lọc giá/feedback để thấy cả thị trường.
        var body = new Dictionary<string, object?>
        {
            ["keywords"] = keyword,
            ["page"] = "1",
            ["pageSize"] = "100",
            ["type"] = "all",
            ["location"] = "US",
            ["condition"] = "New",
            ["minPrice"] = "",
            ["maxPrice"] = "",
            ["exclude"] = "",
            ["minFeedback"] = "",
            ["maxFeedback"] = "",
            ["categoryId"] = "",
            ["categoryText"] = "",
            ["subCategoryText"] = "",
            ["userId"] = 0
        };
        using var doc = await SendAsync(HttpMethod.Post, "categoryResearch/getCategoryResearch", body, cancellationToken);
        var result = Result(doc, "getCategoryResearch");
        var listings = new List<ZikResearchListing>();
        var array = result.ValueKind == JsonValueKind.Object && result.TryGetProperty("ebayDataViewmodelList", out var list) ? list : default;
        foreach (var row in ZikJson.Array(array))
        {
            var itemId = ZikJson.Str(row, "itemId");
            if (itemId is null || itemId.Length > 20 || !itemId.All(char.IsAsciiDigit)) continue;
            listings.Add(new ZikResearchListing(
                itemId,
                ZikJson.Str(row, "ebayTitle"),
                ZikJson.Dec(row, "ebayPrice"),
                Math.Max(0, ZikJson.Int(row, "numberOfSales") ?? 0),
                ZikJson.Str(row, "seller"),
                ZikJson.Str(row, "ebayImageUrl"),
                CleanCode(ZikJson.Str(row, "upc")) ?? CleanCode(ZikJson.Str(row, "ean")),
                ZikJson.Str(row, "category"),
                ZikJson.Bool(row, "isAmzUSDropship"),
                ZikJson.Bool(row, "isWalmartDropship"),
                ZikJson.Bool(row, "isAliDropship")));
        }

        return new ZikKeywordResearch(
            ZikJson.Int(result, "totalSales") ?? listings.Sum(x => x.Sales),
            ZikJson.Int(result, "successItem") ?? listings.Count(x => x.Sales > 0),
            listings.Count,
            ZikJson.Long(result, "totalListing"),
            ZikJson.Dec(result, "averagePrice"),
            listings);
    }

    public async Task<ZikSellerResearch> GetSellerResearchAsync(string sellerName, CancellationToken cancellationToken)
    {
        // Đúng body trang Competitor Research gửi (chụp 2026-10-11): cửa sổ 30/14/7 ngày, trang đầu 50 listing.
        var body = new Dictionary<string, object?>
        {
            ["competitor"] = sellerName,
            ["dateRange"] = "30,14,7",
            ["sevenDaysMinSales"] = null, ["sevenDaysMaxSales"] = null,
            ["fourteenDaysMinSales"] = null, ["fourteenDaysMaxSales"] = null,
            ["twentyOneDaysMinSales"] = null, ["twentyOneDaysMaxSales"] = null,
            ["thirtyDaysMinSales"] = null, ["thirtyDaysMaxSales"] = null,
            ["minCurrentPrice"] = null, ["maxCurrentPrice"] = null,
            ["totalSalesMin"] = null, ["totalSalesMax"] = null,
            ["searchText"] = "",
            ["sortColumn"] = "",
            ["start"] = 0,
            ["sortColumnDirection"] = "des",
            ["refreshPool"] = false,
            ["sourceWebsite"] = "",
            ["marketplace"] = "",
            ["getDetails"] = true
        };
        using var doc = await SendAsync(HttpMethod.Post, "CompetitiorResearch/ebay/store-search", body, cancellationToken);
        var result = Result(doc, "store-search");
        var listings = new List<ZikSellerListing>();
        var array = result.ValueKind == JsonValueKind.Object && result.TryGetProperty("data", out var data) ? data : default;
        foreach (var row in ZikJson.Array(array))
        {
            var itemId = ZikJson.Str(row, "itemID");
            if (itemId is null || itemId.Length > 20 || !itemId.All(char.IsAsciiDigit)) continue;
            listings.Add(new ZikSellerListing(
                itemId,
                ZikJson.Str(row, "title"),
                ZikJson.Dec(row, "currentPrice"),
                ZikJson.Int(row, "sevenDaysSales"),
                ZikJson.Int(row, "fourteenDaysSales"),
                ZikJson.Int(row, "thirtyDaysSales"),
                ZikJson.Int(row, "quantitySold"),
                ZikJson.Str(row, "ebayImage"),
                ZikJson.Date(row, "uploadDate")));
        }

        return new ZikSellerResearch(
            ZikJson.Str(result, "sellerName") ?? sellerName,
            ZikJson.Int(result, "activeListings"),
            ZikJson.Dec(result, "sellThrough"),
            ZikJson.Int(result, "quantitySold"),
            ZikJson.Dec(result, "totalEarnings"),
            ZikJson.Dec(result, "averagePrice"),
            ZikJson.Long(result, "feedback"),
            ZikJson.Str(result, "countryCode"),
            ZikJson.Bool(result, "isAmzDropshipUS"),
            ZikJson.Bool(result, "isWalmartDropship"),
            ZikJson.Bool(result, "isAliDroppship"),
            listings);
    }

    public async Task<IReadOnlyList<ZikNiche>> GetTrendingNichesAsync(CancellationToken cancellationToken)
    {
        using var doc = await SendAsync(HttpMethod.Get, $"DashboardInsight/TrendingeBayNiches?{InsightQuery}", null, cancellationToken);
        return ZikJson.Array(Result(doc, "TrendingeBayNiches"))
            .Select(row => (Keyword: ZikJson.Str(row, "keywords"), Row: row))
            .Where(x => x.Keyword is not null)
            .Select(x => new ZikNiche(x.Keyword!, ZikJson.Dec(x.Row, "salesEarning"), ZikJson.Bool(x.Row, "isFire")))
            .ToList();
    }

    public async Task<IReadOnlyList<ZikTrendingSeller>> GetTrendingSellersAsync(CancellationToken cancellationToken)
    {
        using var doc = await SendAsync(HttpMethod.Get, $"DashboardInsight/TrendingeBaySeller?{InsightQuery}", null, cancellationToken);
        return ZikJson.Array(Result(doc, "TrendingeBaySeller"))
            .Select(row => (Name: ZikJson.Str(row, "sellerName"), Row: row))
            .Where(x => x.Name is not null)
            .Select(x => new ZikTrendingSeller(x.Name!, ZikJson.Long(x.Row, "feedback"), ZikJson.Long(x.Row, "sales"), ZikJson.Bool(x.Row, "isFire"), ZikJson.Str(x.Row, "sellerLocation")))
            .ToList();
    }

    public async Task<IReadOnlyList<ZikUpcomingEvent>> GetUpcomingEventsAsync(CancellationToken cancellationToken)
    {
        using var doc = await SendAsync(HttpMethod.Get, "DashboardInsight/UpcomingEvent?globalId=US", null, cancellationToken);
        var events = new List<ZikUpcomingEvent>();
        foreach (var row in ZikJson.Array(Result(doc, "UpcomingEvent")))
        {
            var name = ZikJson.Str(row, "eventName");
            if (name is null) continue;
            var keywords = row.TryGetProperty("trendingNiche", out var niches)
                ? ZikJson.Array(niches).Where(n => n.ValueKind == JsonValueKind.String).Select(n => n.GetString()!.Trim()).Where(n => n.Length > 0).ToList()
                : [];
            DateOnly? date = DateOnly.TryParse(ZikJson.Str(row, "eventDate"), System.Globalization.CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
            events.Add(new ZikUpcomingEvent(name, date, keywords));
        }

        return events;
    }

    public async Task<IReadOnlyList<ZikWeeklyBestSeller>> GetWeeklyBestSellersAsync(CancellationToken cancellationToken)
    {
        using var doc = await SendAsync(HttpMethod.Get, "Dashboard/GetEbayWeeklyBestSellers", null, cancellationToken);
        return ZikJson.Array(Result(doc, "GetEbayWeeklyBestSellers"))
            .Select(row => (Id: ZikJson.Str(row, "itemId"), Row: row))
            .Where(x => x.Id is not null && x.Id.Length <= 20 && x.Id.All(char.IsAsciiDigit))
            .Select(x => new ZikWeeklyBestSeller(x.Id!, ZikJson.Str(x.Row, "title"), ZikJson.Int(x.Row, "sevenDaySales"),
                ZikJson.Dec(x.Row, "currentPrice"), ZikJson.Str(x.Row, "ebayUsername"), ZikJson.Str(x.Row, "ebayImage")))
            .ToList();
    }

    public async Task<IReadOnlyList<ZikExplorerItem>> ExploreProductsAsync(ZikExplorerQuery query, int page, CancellationToken cancellationToken)
    {
        // Đúng body trang Product Explorer gửi (chụp 2026-10-11). Gọi thẳng API không trừ lượt "EbayPe" (100/kỳ) — chỉ nút Search
        // trên trang trừ; lật trang cũng không trừ. Mỗi bộ lọc tối đa ~11 trang × 100 listing, xếp theo bán 30 ngày.
        var body = new Dictionary<string, object?>
        {
            ["keywords"] = query.Keywords ?? "",
            ["excludedKeywords"] = "",
            ["marketplace"] = "ebay.com",
            ["shippingLocation"] = "United States",
            ["listingType"] = "",
            ["condition"] = "",
            ["categories"] = query.Category ?? "",
            ["salesDateRange"] = "7,14,30",
            ["salesMin"] = query.SalesMin,
            ["salesMax"] = null,
            ["revenueMin"] = null,
            ["revenueMax"] = null,
            ["priceMin"] = query.PriceMin,
            ["priceMax"] = query.PriceMax,
            ["isAmazonUSDropShipping"] = query.AmazonUsOnly,
            ["isAmazonUKDropShipping"] = false,
            ["isWalmartDropShipping"] = query.WalmartOnly,
            ["isAliDropShipping"] = false,
            ["exactItems"] = false,
            ["similarItems"] = false,
            ["excludeVero"] = query.ExcludeVero,
            ["excludeRisky"] = query.ExcludeRisky,
            ["orderBy"] = "thirtyDaysSales",
            ["direction"] = "desc",
            ["pageSize"] = 100,
            ["pageNumber"] = Math.Max(1, page)
        };
        using var doc = await SendAsync(HttpMethod.Post, "productExplorer/ebay/search", body, cancellationToken);
        return ZikJson.Array(Result(doc, "productExplorer"))
            .Select(row => (Id: ZikJson.Str(row, "itemId"), Row: row))
            .Where(x => x.Id is not null && x.Id.Length <= 20 && x.Id.All(char.IsAsciiDigit))
            .Select(x => new ZikExplorerItem(
                x.Id!,
                ZikJson.Str(x.Row, "title"),
                ZikJson.Dec(x.Row, "currentPrice"),
                ZikJson.Str(x.Row, "seller"),
                ZikJson.Str(x.Row, "imageUrl"),
                ZikJson.Date(x.Row, "uploadDate"),
                ZikJson.Int(x.Row, "sevenDaysSales"),
                ZikJson.Int(x.Row, "fourteenDaysSales"),
                ZikJson.Int(x.Row, "thirtyDaysSales"),
                ZikJson.Dec(x.Row, "thirtyDaysRevenue"),
                ZikJson.Bool(x.Row, "isAmzDropshipUS"),
                ZikJson.Bool(x.Row, "isWalmartDropship"),
                ZikJson.Bool(x.Row, "isAliDroppship")))
            .ToList();
    }

    public async Task<IReadOnlyList<ZikBestSellingItem>> GetBestSellingItemsAsync(CancellationToken cancellationToken)
    {
        // Trang "500 Best Selling Items on eBay" — bán chạy 48 giờ qua, chỉ eBay US. Giá là chuỗi "$24.00".
        using var doc = await SendAsync(HttpMethod.Get, "ZikPro/GetBestSellingItems?location=EBAY-US", null, cancellationToken);
        return ZikJson.Array(Result(doc, "GetBestSellingItems"))
            .Select(row => (Id: ZikJson.Str(row, "itemID"), Row: row))
            .Where(x => x.Id is not null && x.Id.Length <= 20 && x.Id.All(char.IsAsciiDigit))
            .Select(x => new ZikBestSellingItem(
                x.Id!,
                ZikJson.Str(x.Row, "title"),
                Money(ZikJson.Str(x.Row, "currentPrice")),
                ZikJson.Int(x.Row, "numberOfSales"),
                ZikJson.Str(x.Row, "ebayUsername"),
                ZikJson.Str(x.Row, "picture")))
            .ToList();
    }

    public async Task<ZikAmazonMatch?> FindAmazonMatchAsync(string ebayItemId, decimal ebayPrice, CancellationToken cancellationToken)
    {
        // Nút "tìm hàng Amazon" của Product Explorer (chụp 2026-10-11): POST với tham số trên URL, không trừ lượt.
        var path = string.Create(CultureInfo.InvariantCulture,
            $"ThirdParty/FindItemOnAmazon?ebayId={Uri.EscapeDataString(ebayItemId)}&originalPrice={ebayPrice}&isUK=false&isUS=true");
        using var doc = await SendAsync(HttpMethod.Post, path, null, cancellationToken);
        var result = Result(doc, "FindItemOnAmazon");
        var data = result.ValueKind == JsonValueKind.Object && result.TryGetProperty("data", out var d) ? d : default;
        var asin = ZikJson.Str(data, "asin")?.ToUpperInvariant();
        if (asin is not { Length: 10 } || !asin.All(char.IsAsciiLetterOrDigit)) return null;
        return new ZikAmazonMatch(
            asin,
            ZikJson.Str(data, "title"),
            ZikJson.Dec(data, "price"),
            ZikJson.Str(data, "pictureUrl"),
            data.ValueKind == JsonValueKind.Object && data.TryGetProperty("isPrime", out var prime) && prime.ValueKind is JsonValueKind.True or JsonValueKind.False ? prime.GetBoolean() : null,
            data.ValueKind == JsonValueKind.Object && data.TryGetProperty("outOfStock", out var oos) && oos.ValueKind is JsonValueKind.True or JsonValueKind.False ? oos.GetBoolean() : null,
            ZikJson.Dec(data, "rating"),
            ZikJson.Int(data, "totalReviews"));
    }

    public async Task<ZikAmazonMatch?> FindWalmartMatchAsync(string ebayItemId, CancellationToken cancellationToken)
    {
        // Nút "tìm hàng Walmart" của ZIK: POST thirdParty/FindItemOnWalmart?ebayId= → result.item (trang ZIK đọc asin = mã Walmart,
        // amazonTitle / amazonImageURL / amazonFormattedPrice / outOfStock — tên trường dùng chung với Amazon). Lạ dạng thì coi như không thấy.
        var path = $"thirdParty/FindItemOnWalmart?ebayId={Uri.EscapeDataString(ebayItemId)}";
        using var doc = await SendAsync(HttpMethod.Post, path, null, cancellationToken);
        var result = Result(doc, "FindItemOnWalmart");
        var item = result.ValueKind == JsonValueKind.Object && result.TryGetProperty("item", out var i) ? i : default;
        if (item.ValueKind != JsonValueKind.Object)
        {
            _logger.LogInformation("ZIK FindItemOnWalmart không có item (trường: {Fields}).",
                result.ValueKind == JsonValueKind.Object ? string.Join(",", result.EnumerateObject().Select(p => p.Name).Take(12)) : result.ValueKind.ToString());
            return null;
        }

        var id = ZikJson.Str(item, "asin") ?? ZikJson.Str(item, "itemId");
        if (id is not { Length: >= 5 and <= 20 } || !id.All(char.IsAsciiDigit)) return null;
        return new ZikAmazonMatch(
            id,
            ZikJson.Str(item, "amazonTitle") ?? ZikJson.Str(item, "title"),
            ZikJson.Dec(item, "amazonPrice") ?? Money(ZikJson.Str(item, "amazonFormattedPrice")) ?? ZikJson.Dec(item, "price"),
            ZikJson.Str(item, "amazonImageURL") ?? ZikJson.Str(item, "pictureUrl"),
            null,
            item.TryGetProperty("outOfStock", out var oos) && oos.ValueKind is JsonValueKind.True or JsonValueKind.False ? oos.GetBoolean() : null,
            null,
            null);
    }

    private static decimal? Money(string? text) =>
        decimal.TryParse(text?.Replace("$", "").Replace(",", "").Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : null;

    // ZIK trả "Does not apply" hoặc rỗng khi listing không có mã.
    private static string? CleanCode(string? code) =>
        code is { Length: >= 8 and <= 14 } && code.All(char.IsAsciiDigit) ? code : null;

    public async Task EnsureSessionAsync(CancellationToken cancellationToken)
    {
        await GetAccessTokenAsync(cancellationToken);
    }

    // Lượt Ali mẫu trả supplierLink "https://www.amazon.com/dp/" rỗng mã — coi như không có link.
    private static string? NullIfBareDp(string? link) =>
        link is null || link.EndsWith("/dp/", StringComparison.OrdinalIgnoreCase) ? null : link;

    private static JsonElement Result(JsonDocument doc, string what)
    {
        var root = doc.RootElement;
        if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("result", out var result)) return result;
        throw new ZikException("bad_response", $"ZIK trả dữ liệu {what} không đúng dạng.");
    }

    private async Task<JsonDocument> SendAsync(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        var token = await GetAccessTokenAsync(cancellationToken);
        var response = await RawSendAsync(method, path, body, token, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized && !_loggedInThisRun)
        {
            // Luồng khác có thể đang đăng nhập lại (token mới chưa ghi DB): đợi nó xong rồi mới đọc phiên mới nhất.
            await LoginGate.WaitAsync(cancellationToken);
            LoginGate.Release();
        }

        if (response.StatusCode == HttpStatusCode.Unauthorized && !_loggedInThisRun
            && await _store.LoadFreshAsync(cancellationToken) is { AccessToken: { } other } fresh && other != token
            && fresh.AccessTokenExpiresAt > _time.GetUtcNow() + ExpirySafety && !(fresh.YieldUntil > _time.GetUtcNow()))
        {
            // Job khác của chính máy chủ vừa đăng nhập lại (token của mình bị thay) — dùng phiên mới, thử lại một lần.
            response.Dispose();
            Adopt(fresh);
            token = other;
            response = await RawSendAsync(method, path, body, token, cancellationToken);
        }

        if (response.StatusCode == HttpStatusCode.Unauthorized && !_loggedInThisRun)
        {
            response.Dispose();
            // Token còn hạn mà bị từ chối = có người vừa đăng nhập tài khoản ở nơi khác (ZIK chỉ giữ một phiên) — thường là
            // Minsu mở ZIK trên trình duyệt. Đăng nhập lại ngay sẽ đẩy Minsu ra, nên nhường phiên vài giờ rồi mới lấy lại.
            var now = _time.GetUtcNow();
            var until = now + _options.SessionYield;
            _logger.LogWarning("ZIK từ chối phiên còn hạn ở {Path} — tài khoản vừa đăng nhập nơi khác; nhường phiên tới {Until:u}.", PathOnly(path), until);
            _session = _session! with { AccessToken = null, AccessTokenExpiresAt = null, YieldUntil = until };
            await _store.RecordSessionTakenAsync(now, until, cancellationToken);
            throw new ZikException("session_taken", $"Tài khoản ZIK vừa đăng nhập ở nơi khác — máy chủ nhường phiên tới {until:HH:mm} UTC.");
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("ZIK trả {Status} ở {Path}.", (int)response.StatusCode, PathOnly(path));
                throw new ZikException("http_error", $"ZIK trả lỗi {(int)response.StatusCode} ở {PathOnly(path)}.");
            }

            var doc = await ReadJsonAsync(response, path, cancellationToken);
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("success", out var success)
                && success.ValueKind == JsonValueKind.False)
            {
                var message = ZikJson.Str(doc.RootElement, "message");
                doc.Dispose();
                _logger.LogWarning("ZIK báo không thành công ở {Path}.", PathOnly(path));
                throw new ZikException("bad_response", $"ZIK báo lỗi ở {PathOnly(path)}: {Shorten(message)}");
            }

            return doc;
        }
    }

    private async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken)
    {
        if (!_options.IsConfigured)
        {
            throw new ZikException("not_configured", "Chưa cấu hình ZIK_EMAIL / ZIK_PASSWORD trong .env của máy chủ.");
        }

        if (_session is null)
        {
            _session = await _store.LoadAsync(cancellationToken);
            _cookies = new Dictionary<string, string>(_session.Cookies, StringComparer.Ordinal);
        }

        var now = _time.GetUtcNow();
        if (_session.YieldUntil is { } yieldUntil && yieldUntil > now)
        {
            throw new ZikException("session_yielded", $"Tài khoản ZIK đang dùng ở nơi khác — máy chủ nhường phiên tới {yieldUntil:HH:mm} UTC.");
        }

        if (_session.AccessToken is { } current && _session.AccessTokenExpiresAt > now + ExpirySafety)
        {
            return current;
        }

        await LoginGate.WaitAsync(cancellationToken);
        try
        {
            // Job khác có thể vừa đăng nhập trong lúc chờ khóa → đọc phiên mới nhất trong DB trước, dùng lại nếu còn hạn.
            Adopt(await _store.LoadFreshAsync(cancellationToken));
            now = _time.GetUtcNow();
            if (_session.YieldUntil is { } freshYield && freshYield > now)
            {
                throw new ZikException("session_yielded", $"Tài khoản ZIK đang dùng ở nơi khác — máy chủ nhường phiên tới {freshYield:HH:mm} UTC.");
            }

            if (_session.AccessToken is { } shared && _session.AccessTokenExpiresAt > now + ExpirySafety)
            {
                return shared;
            }

            if (_cookies.Count > 0 && await TryRefreshAsync(cancellationToken) is { } refreshed)
            {
                return refreshed;
            }

            return await LoginAsync(cancellationToken);
        }
        finally
        {
            LoginGate.Release();
        }
    }

    private void Adopt(ZikSession session)
    {
        _session = session;
        _cookies = new Dictionary<string, string>(session.Cookies, StringComparer.Ordinal);
    }

    /// <summary>Refresh bằng cookie; hỏng kiểu gì (mã lỗi, 204, HTML, mất mạng) cũng trả null để quay sang đăng nhập — không kẹt phiên.</summary>
    private async Task<string?> TryRefreshAsync(CancellationToken cancellationToken)
    {
        string? token;
        try
        {
            using var response = await RawSendAsync(HttpMethod.Get, "auth/refresh", null, _session!.AccessToken, cancellationToken);
            if (!response.IsSuccessStatusCode) return null;
            using var doc = await ReadJsonAsync(response, "auth/refresh", cancellationToken);
            token = ZikJson.Str(doc.RootElement, "message");
            if (!ZikJson.LooksLikeJwt(token) && doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("result", out var result))
            {
                token = ZikJson.Str(result, "accessToken");
            }
        }
        catch (ZikException ex)
        {
            _logger.LogInformation("Gia hạn phiên ZIK không được ({Code}); sẽ đăng nhập lại.", ex.Code);
            return null;
        }

        var expiresAt = ZikJson.JwtExpiry(token);
        if (token is null || expiresAt is null || expiresAt <= _time.GetUtcNow() + ExpirySafety) return null;
        _session = _session with { AccessToken = token, AccessTokenExpiresAt = expiresAt, Cookies = new Dictionary<string, string>(_cookies) };
        await _store.SaveAsync(_session, loggedIn: false, cancellationToken);
        return token;
    }

    private async Task<string> LoginAsync(CancellationToken cancellationToken)
    {
        var session = _session!;
        var now = _time.GetUtcNow();
        if (session.LoginBlocked)
        {
            throw new ZikException("login_blocked", "ZIK đã từ chối email/mật khẩu. Sửa .env rồi bấm \"Thử kết nối lại\".");
        }

        if (session.LastLoginAt is { } last && now - last < _options.ReloginCooldown)
        {
            throw new ZikException("login_cooldown", $"Vừa đăng nhập ZIK lúc {last:HH:mm} UTC — chờ tới {last + _options.ReloginCooldown:HH:mm} UTC mới thử lại.");
        }

        var body = new { email = _options.Email, password = _options.Password, sessionID = (string?)null, zuda = false };
        using var response = await RawSendAsync(HttpMethod.Post, "auth/login", body, null, cancellationToken);
        string? token = null;
        if (response.IsSuccessStatusCode)
        {
            using var doc = await ReadJsonAsync(response, "auth/login", cancellationToken);
            if (doc.RootElement.TryGetProperty("result", out var result)) token = ZikJson.Str(result, "accessToken");
        }

        if (!ZikJson.LooksLikeJwt(token))
        {
            var status = (int)response.StatusCode;
            var rejected = response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden || response.IsSuccessStatusCode;
            var error = rejected
                ? "ZIK từ chối đăng nhập — kiểm ZIK_EMAIL / ZIK_PASSWORD và gói ZIK còn hạn."
                : $"Không đăng nhập được ZIK (mã {status}). Sẽ thử lại sau.";
            _logger.LogWarning("Đăng nhập ZIK thất bại, mã {Status}.", status);
            await _store.RecordLoginErrorAsync(error, block: rejected, now, cancellationToken);
            _session = session with { LastLoginAt = now, LoginBlocked = rejected || session.LoginBlocked };
            throw new ZikException(rejected ? "login_failed" : "http_error", error);
        }

        _session = new ZikSession(token, ZikJson.JwtExpiry(token) ?? now.AddHours(5), new Dictionary<string, string>(_cookies), now, false);
        _loggedInThisRun = true;
        await _store.SaveAsync(_session, loggedIn: true, cancellationToken);
        _logger.LogInformation("Đã đăng nhập ZIK, phiên tới {ExpiresAt:u}.", _session.AccessTokenExpiresAt);
        return token!;
    }

    private async Task<HttpResponseMessage> RawSendAsync(HttpMethod method, string path, object? body, string? token, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, new Uri(_baseUri, path));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.TryAddWithoutValidation("Origin", AppOrigin);
        request.Headers.Referrer = new Uri(AppOrigin + "/");
        request.Headers.TryAddWithoutValidation("User-Agent", BrowserUserAgent);
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (_cookies.Count > 0) request.Headers.TryAddWithoutValidation("Cookie", string.Join("; ", _cookies.Select(c => $"{c.Key}={c.Value}")));
        if (body is not null) request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");

        await ThrottleAsync(cancellationToken);
        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Không gọi được ZIK ở {Path}: {Error}", PathOnly(path), ex.GetType().Name);
            throw new ZikException("http_error", $"Không kết nối được ZIK ({PathOnly(path)}).");
        }

        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            // ZIK báo gọi quá nhanh: cả tiến trình giảm một nửa tốc độ và nghỉ 10 phút.
            response.Dispose();
            _pacer.OnThrottled();
            _logger.LogWarning("ZIK trả 429 ở {Path} — giảm tốc còn {Rate} lệnh/phút, nghỉ tới {Until:u}.", PathOnly(path), _pacer.Rate, _pacer.CooldownUntil);
            throw new ZikException("rate_limited", $"ZIK báo gọi quá nhanh ({PathOnly(path)}) — máy chủ giảm tốc còn {_pacer.Rate} lệnh/phút, nghỉ 10 phút.");
        }

        await CaptureCookiesAsync(response, cancellationToken);
        return response;
    }

    private async Task CaptureCookiesAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (!response.Headers.TryGetValues("Set-Cookie", out var headers)) return;
        var changed = false;
        foreach (var header in headers)
        {
            var pair = header.Split(';', 2)[0];
            var separator = pair.IndexOf('=');
            if (separator <= 0) continue;
            var name = pair[..separator].Trim();
            var value = pair[(separator + 1)..].Trim();
            var expired = header.Contains("max-age=0", StringComparison.OrdinalIgnoreCase) || value.Length == 0;
            if (expired) changed |= _cookies.Remove(name);
            else if (!_cookies.TryGetValue(name, out var old) || old != value)
            {
                _cookies[name] = value;
                changed = true;
            }
        }

        if (changed && _session is not null && _session.AccessToken is not null)
        {
            // Chỉ ghi cookie: ghi cả phiên ở đây có thể đè token mới hơn job khác vừa lấy (→ 401 → nhường phiên nhầm).
            _session = _session with { Cookies = new Dictionary<string, string>(_cookies) };
            await _store.SaveCookiesAsync(_session.Cookies, cancellationToken);
        }
    }

    // Mọi lệnh (kể cả đăng nhập) đi qua bộ điều tốc chung của tiến trình; test đặt MinRequestInterval = 0 để bỏ qua.
    private Task ThrottleAsync(CancellationToken cancellationToken) =>
        _options.MinRequestInterval <= TimeSpan.Zero ? Task.CompletedTask : _pacer.WaitTurnAsync(_options.MinRequestInterval, cancellationToken);

    private async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response, string path, CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        }
        catch (JsonException)
        {
            _logger.LogWarning("ZIK trả nội dung không phải JSON ở {Path}.", PathOnly(path));
            throw new ZikException("bad_response", $"ZIK trả nội dung không đọc được ở {PathOnly(path)}.");
        }
    }

    private static string PathOnly(string path) => path.Split('?', 2)[0];

    private static string Shorten(string? message) =>
        string.IsNullOrWhiteSpace(message) ? "không rõ lý do" : message.Length <= 160 ? message : message[..160] + "…";
}

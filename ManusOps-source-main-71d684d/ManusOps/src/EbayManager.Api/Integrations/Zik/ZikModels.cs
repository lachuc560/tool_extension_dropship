namespace EbayManager.Api.Integrations.Zik;

/// <summary>Lỗi khi nói chuyện với ZIK. Code: not_configured | login_failed | login_blocked | login_cooldown | http_error | bad_response.</summary>
public sealed class ZikException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;

    /// <summary>Máy chủ đang nhường phiên ZIK cho người dùng (session_taken / session_yielded) — không phải lỗi.</summary>
    public bool IsSessionYield => Code is "session_taken" or "session_yielded";
}

public record ZikLimits(int ScansLeft, int Limit, bool LimitReached);

public record ZikTrendingProduct(
    string EbayItemId,
    string? Asin,
    string? Title,
    decimal? Price,
    decimal? Profit,
    int? Sales,
    int? TotalSold,
    string? Seller,
    string? ImageUrl,
    bool IsFire);

public record ZikTrendingResult(IReadOnlyList<ZikTrendingProduct> Items, int SkippedRows);

public record ZikAutopilotScan(
    long ScanId,
    string Name,
    string Supplier,
    int ItemFound,
    int DateRange,
    DateTimeOffset CreatedAt,
    bool Completed);

public record ZikAutopilotRow(
    long ScanId,
    string EbayItemId,
    string? EbayUrl,
    string? EbayTitle,
    decimal? EbayPrice,
    string? EbayImageUrl,
    string Supplier,
    string? Asin,
    string? SupplierUrl,
    string? SupplierTitle,
    decimal? SupplierPrice,
    string? SupplierImageUrl,
    int? Sales,
    int? Competition,
    decimal? Profit,
    decimal? RoiPercent,
    decimal? SellThroughPercent,
    decimal? SuccessRatePercent);

public record ZikAutopilotPage(IReadOnlyList<ZikAutopilotRow> Rows, int RecordsTotal, int SkippedRows);

/// <summary>Bộ lọc một lượt Autopilot. Mặc định là bộ "nới" AI chốt 2026-10-10 (bộ gốc ZIK chỉ ra 2 sản phẩm/lượt).</summary>
public record ZikAutopilotFilters
{
    public string Name { get; init; } = "ManusOps Amazon";
    public string Supplier { get; init; } = "US";
    public int SaleRange { get; init; } = 30;
    public decimal PriceFrom { get; init; } = 15;
    public decimal PriceTo { get; init; } = 200;
    public int SalesFrom { get; init; } = 10;
    public int CompetitionFrom { get; init; } = 3;
    public int NumberOfProducts { get; init; } = 100;

    /// <summary>Đúng 26 trường của lệnh AutoPilot/StartScan mà trang ZIK gửi (chụp 2026-10-10).</summary>
    public Dictionary<string, object?> ToRequestBody(string name) => new()
    {
        ["name"] = name,
        ["supplier"] = Supplier,
        ["saleRange"] = SaleRange,
        ["categories"] = null,
        ["priceFrom"] = PriceFrom,
        ["priceTo"] = PriceTo,
        ["salesfrom"] = SalesFrom,
        ["sellThroughfrom"] = 0,
        ["sellThrough"] = null,
        ["sucessRatefrom"] = 0,
        ["sucessRate"] = null,
        ["minTotalReviews"] = 0,
        ["maxTotalReviews"] = 0,
        ["competitionfrom"] = CompetitionFrom,
        ["roifrom"] = 0,
        ["roi"] = null,
        ["rating"] = null,
        ["minBsr"] = 0,
        ["maxBsr"] = 0,
        ["numberOfProducts"] = NumberOfProducts,
        ["onlyPrime"] = 0,
        ["similar"] = false,
        ["profitfrom"] = 0,
        ["profit"] = null,
        ["chunk"] = 0,
        ["categoriesRequest"] = null
    };
}

/// <summary>Một listing eBay trong kết quả Category Research. Sales = numberOfSales ZIK trả (đếm theo cửa sổ của ZIK).</summary>
public record ZikResearchListing(
    string ItemId,
    string? Title,
    decimal? Price,
    int Sales,
    string? Seller,
    string? ImageUrl,
    string? Upc,
    string? CategoryId,
    bool IsAmazonDropship,
    bool IsWalmartDropship,
    bool IsAliDropship);

/// <summary>Kết quả categoryResearch/getCategoryResearch cho một keyword (trang đầu, tối đa 100 listing).</summary>
public record ZikKeywordResearch(
    int TotalSales,
    int ListingsWithSales,
    int ListingsReturned,
    long? TotalListings,
    decimal? AveragePrice,
    IReadOnlyList<ZikResearchListing> Listings);

public record ZikNiche(string Keyword, decimal? SalesEarning, bool IsFire);

public record ZikTrendingSeller(string SellerName, long? Feedback, long? Sales, bool IsFire, string? Location);

public record ZikUpcomingEvent(string Name, DateOnly? Date, IReadOnlyList<string> Keywords);

public record ZikWeeklyBestSeller(string ItemId, string? Title, int? SevenDaySales, decimal? Price, string? Seller, string? ImageUrl);

public record ZikSellerListing(
    string ItemId,
    string? Title,
    decimal? Price,
    int? Sales7d,
    int? Sales14d,
    int? Sales30d,
    int? QuantitySold,
    string? ImageUrl,
    DateTimeOffset? UploadedAt);

/// <summary>Kết quả CompetitiorResearch/ebay/store-search (dateRange 30,14,7) — chỉ số shop + 50 listing đầu.</summary>
public record ZikSellerResearch(
    string SellerName,
    int? ActiveListings,
    decimal? SellThroughPercent,
    int? QuantitySold,
    decimal? TotalEarnings,
    decimal? AveragePrice,
    long? Feedback,
    string? CountryCode,
    bool IsAmazonDropship,
    bool IsWalmartDropship,
    bool IsAliDropship,
    IReadOnlyList<ZikSellerListing> Listings);

/// <summary>Phiên ZIK của máy chủ. Cookies chứa refresh httpOnly của api.zikanalytics.com.</summary>
public record ZikSession(
    string? AccessToken,
    DateTimeOffset? AccessTokenExpiresAt,
    IReadOnlyDictionary<string, string> Cookies,
    DateTimeOffset? LastLoginAt,
    bool LoginBlocked,
    DateTimeOffset? YieldUntil = null)
{
    public static ZikSession Empty { get; } = new(null, null, new Dictionary<string, string>(), null, false);
}

public interface IZikSessionStore
{
    Task<ZikSession> LoadAsync(CancellationToken cancellationToken);

    /// <summary>Đọc phiên mới nhất trong DB (không dùng bản đã nạp) — để thấy token job khác vừa lấy.</summary>
    Task<ZikSession> LoadFreshAsync(CancellationToken cancellationToken);

    /// <summary>Lưu phiên mới. <paramref name="loggedIn"/> = vừa đăng nhập thành công → xóa lỗi đăng nhập cũ.</summary>
    Task SaveAsync(ZikSession session, bool loggedIn, CancellationToken cancellationToken);

    Task RecordLoginErrorAsync(string error, bool block, DateTimeOffset attemptedAt, CancellationToken cancellationToken);

    /// <summary>Chỉ cập nhật cookie (phản hồi thường có Set-Cookie) — không đụng token.</summary>
    Task SaveCookiesAsync(IReadOnlyDictionary<string, string> cookies, CancellationToken cancellationToken);

    /// <summary>Phiên bị đăng nhập nơi khác chiếm: bỏ token, nhường tới <paramref name="yieldUntil"/>.</summary>
    Task RecordSessionTakenAsync(DateTimeOffset takenAt, DateTimeOffset yieldUntil, CancellationToken cancellationToken);
}

/// <summary>Bộ lọc Product Explorer (eBay US): theo danh mục cấp 1 (tên tiếng Anh như trang ZIK) hoặc keyword.</summary>
public record ZikExplorerQuery(string? Keywords, string? Category, bool AmazonUsOnly, decimal? PriceMin, decimal? PriceMax, int? SalesMin, bool ExcludeVero, bool ExcludeRisky,
    bool WalmartOnly = false);

public record ZikExplorerItem(
    string ItemId,
    string? Title,
    decimal? Price,
    string? Seller,
    string? ImageUrl,
    DateTimeOffset? UploadedAt,
    int? Sales7d,
    int? Sales14d,
    int? Sales30d,
    decimal? Revenue30d,
    bool IsAmazonUs,
    bool IsWalmart,
    bool IsAli);

/// <summary>Một dòng "500 Best Selling Items on eBay": số bán là 48 giờ qua.</summary>
public record ZikBestSellingItem(string ItemId, string? Title, decimal? Price, int? Sales48h, string? Seller, string? ImageUrl);

public record ZikAmazonMatch(string Asin, string? Title, decimal? Price, string? ImageUrl, bool? Prime, bool? OutOfStock, decimal? Rating, int? Reviews);

public interface IZikClient
{
    bool IsConfigured { get; }
    Task<ZikLimits> GetLimitsAsync(string tool, CancellationToken cancellationToken);
    Task<ZikTrendingResult> GetTrendingProductsAsync(string sourceProduct, CancellationToken cancellationToken);
    Task<IReadOnlyList<ZikAutopilotScan>> GetAutopilotScansAsync(CancellationToken cancellationToken);
    Task<ZikAutopilotPage> GetAutopilotScanPageAsync(long scanId, int start, int length, CancellationToken cancellationToken);
    Task StartAutopilotScanAsync(ZikAutopilotFilters filters, string name, CancellationToken cancellationToken);

    // Phần 2 — nghiên cứu (không tính lượt trong gói Pro Plus).
    Task<ZikKeywordResearch> GetKeywordResearchAsync(string keyword, CancellationToken cancellationToken);
    Task<ZikSellerResearch> GetSellerResearchAsync(string sellerName, CancellationToken cancellationToken);
    Task<IReadOnlyList<ZikNiche>> GetTrendingNichesAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<ZikTrendingSeller>> GetTrendingSellersAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<ZikUpcomingEvent>> GetUpcomingEventsAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<ZikWeeklyBestSeller>> GetWeeklyBestSellersAsync(CancellationToken cancellationToken);

    /// <summary>Bảo đảm có token còn hạn (refresh hoặc đăng nhập). Dùng cho nút "Thử kết nối lại".</summary>
    Task EnsureSessionAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<ZikExplorerItem>> ExploreProductsAsync(ZikExplorerQuery query, int page, CancellationToken cancellationToken);

    Task<IReadOnlyList<ZikBestSellingItem>> GetBestSellingItemsAsync(CancellationToken cancellationToken);

    /// <summary>Hàng Amazon US tương ứng một listing eBay; null khi ZIK không tìm thấy.</summary>
    Task<ZikAmazonMatch?> FindAmazonMatchAsync(string ebayItemId, decimal ebayPrice, CancellationToken cancellationToken);

    /// <summary>Hàng Walmart tương ứng một listing eBay (Asin = mã Walmart); null khi ZIK không tìm thấy.</summary>
    Task<ZikAmazonMatch?> FindWalmartMatchAsync(string ebayItemId, CancellationToken cancellationToken);
}

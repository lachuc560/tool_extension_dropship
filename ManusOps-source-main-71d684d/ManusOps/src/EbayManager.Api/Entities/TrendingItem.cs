namespace EbayManager.Api.Entities;

public enum TrendingSupplier
{
    AmazonUS = 0,
    AmazonUK = 1,
    Walmart = 2,
    AliExpress = 3,
    Unknown = 9
}

public enum TrendingOrigin
{
    ZikTrending = 0, // DashboardInsight/TrendingProducts — không tốn lượt
    ZikAutopilot = 1, // kết quả một lượt Autopilot (OriginRef = autoScanId)
    ZikKeyword = 2,   // listing bán chạy của một keyword trong kho nghiên cứu (ResearchKeywordId)
    ZikSeller = 3,    // listing bán chạy của một shop đang theo dõi
    Agent = 4,        // Muse / Grokbot đề xuất qua /api/agent (Status = Proposed tới khi người duyệt)
    ZikExplorer = 5,  // Product Explorer: listing eBay US đang dropship từ Amazon US, bán 7/14/30 ngày — không tốn lượt
    ZikBestSelling = 6, // "500 Best Selling Items on eBay": số bán 48 giờ (SalesWindowDays = 2)
    Terapeak = 7        // listing bán chạy 90 ngày trên eBay (Terapeak của keyword, agent / extension gửi về)
}

public enum TrendingStatus
{
    New = 0,
    Shortlisted = 1, // Đã chọn
    Dismissed = 2,   // Bỏ qua
    Imported = 3,    // Đã nhập — chỉ do TrendingImportLinker đặt khi extension nhập trùng ASIN
    Proposed = 4     // Agent đề xuất — chỉ người duyệt (Admin / nhân viên được bật quyền) chuyển sang Mới hoặc Bỏ qua
}

/// <summary>
/// Một listing eBay đang bán tốt có hàng nguồn (Amazon/Walmart/AliExpress) do ZIK tìm ra. Dùng chung toàn hệ thống
/// (một tài khoản ZIK cho cả công ty). Thấy lại thì chỉ cập nhật số liệu + LastSeenAt, không đổi Status.
/// </summary>
public class TrendingItem
{
    public Guid Id { get; set; }

    public TrendingSupplier Supplier { get; set; }
    public string? SupplierItemId { get; set; } // ASIN với Amazon
    public string? SupplierUrl { get; set; }
    public string? SupplierTitle { get; set; }
    public decimal? SupplierPrice { get; set; }
    public DateTimeOffset? SupplierPriceAt { get; set; } // giá nguồn lấy lúc nào (ZIK đồng bộ / tìm hàng / cập nhật hằng ngày)
    public decimal? SupplierPreviousPrice { get; set; } // giá nguồn lần trước khi giá đổi — hiện tăng/giảm
    public string? SupplierImageUrl { get; set; }

    public string EbayItemId { get; set; } = string.Empty;
    public string EbayUrl { get; set; } = string.Empty;
    public string? EbayTitle { get; set; }
    public decimal? EbayPrice { get; set; }
    public string? EbayImageUrl { get; set; }
    public string? EbaySeller { get; set; }

    public int? Sales { get; set; }
    /// <summary>Số bán lần thấy trước (cùng loại nguồn) — để biết đang lên hay xuống.</summary>
    public int? PreviousSales { get; set; }
    public DateTimeOffset? SalesUpdatedAt { get; set; }
    public int? Sales7d { get; set; }
    public int? SalesWindowDays { get; set; }
    public int? TotalSold { get; set; }
    public int? Competition { get; set; }
    public decimal? Profit { get; set; }
    public decimal? RoiPercent { get; set; }
    public decimal? SellThroughPercent { get; set; }
    public decimal? SuccessRatePercent { get; set; }
    public bool IsFire { get; set; }
    public string? Upc { get; set; }
    /// <summary>Điểm "nên bán" 0–100 (ResearchScoring.ProductScore), tính lại mỗi lần thấy.</summary>
    public int? Score { get; set; }

    public TrendingOrigin Origin { get; set; }
    public long? OriginRef { get; set; }
    public Guid? ResearchKeywordId { get; set; }
    public string? OriginKeyword { get; set; }
    public DateTimeOffset FirstSeenAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset LastSeenAt { get; set; } = DateTimeOffset.UtcNow;
    public int TimesSeen { get; set; } = 1;

    public TrendingStatus Status { get; set; } = TrendingStatus.New;
    public Guid? StatusChangedByUserId { get; set; }
    public DateTimeOffset? StatusChangedAt { get; set; }
    public Guid? SourceProductId { get; set; }

    // Agent: đề xuất sản phẩm (Status = Proposed) hoặc tìm nguồn Amazon cho dòng chưa có (SupplierFoundBy).
    public string? ProposedByAgent { get; set; }
    public Guid? ProposedByApiKeyId { get; set; }
    public string? ProposalReason { get; set; }
    public string? EvidenceJson { get; set; }
    public string? SupplierFoundBy { get; set; }
    public decimal? SupplierRating { get; set; }
    public int? SupplierReviews { get; set; }
    public bool? SupplierPrime { get; set; }
    public bool? SupplierInStock { get; set; }
    public DateTimeOffset? SupplierCheckedAt { get; set; } // lần ZIK tìm hàng Amazon gần nhất (thấy hay không) — 14 ngày mới tìm lại
    public Guid? ReviewedByUserId { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
}

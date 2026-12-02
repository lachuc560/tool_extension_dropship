namespace EbayManager.Api.Entities;

public enum ResearchKeywordSource
{
    Catalog = 0,       // cụm từ lặp trong tên sản phẩm của kho
    ZikNiche = 1,      // DashboardInsight/TrendingeBayNiches
    ZikEvent = 2,      // DashboardInsight/UpcomingEvent (sự kiện mùa vụ)
    ZikBestSeller = 3, // Dashboard/GetEbayWeeklyBestSellers
    Expansion = 4,     // cụm từ lặp trong tên listing bán chạy của keyword nóng
    Seller = 5,        // tên listing bán chạy của seller đang theo dõi
    Manual = 6,
    Agent = 7          // Muse / Grokbot đề xuất qua /api/agent
}

public enum ResearchStatus
{
    Active = 0,
    Paused = 1,
    Rejected = 2,
    Proposed = 3 // agent đề xuất, chờ người duyệt (chỉ khi bật "keyword của agent cũng phải duyệt")
}

public enum ResearchHeat
{
    New = 0, // chưa quét lần nào
    Hot = 1,
    Warm = 2,
    Cold = 3
}

/// <summary>
/// Một keyword trong kho nghiên cứu (dùng chung toàn hệ thống). Máy chủ quét lại theo nhiệt: Hot 2 ngày, Warm 7, Cold 21.
/// Số liệu "Last…" là của lượt gần nhất; lịch sử đầy đủ nằm ở ResearchRuns (giữ vĩnh viễn).
/// </summary>
public class ResearchKeyword
{
    public Guid Id { get; set; }
    /// <summary>Dạng chuẩn hóa (chữ thường, một dấu cách) — khóa duy nhất.</summary>
    public string Keyword { get; set; } = string.Empty;
    public ResearchKeywordSource Source { get; set; }
    public string? SourceDetail { get; set; }
    public string? Reason { get; set; }
    public ResearchStatus Status { get; set; } = ResearchStatus.Active;
    public int Priority { get; set; }
    public DateTimeOffset NextRunAt { get; set; }
    public DateTimeOffset? LastRunAt { get; set; }
    public int RunCount { get; set; }
    public string? LastError { get; set; }

    // ZIK Category Research (lượt gần nhất)
    public int? ZikSales { get; set; }
    public int? ZikPreviousSales { get; set; }
    public int? ZikListingsWithSales { get; set; }
    public int? ZikListingsReturned { get; set; }
    public long? ZikTotalListings { get; set; }
    public decimal? ZikAveragePrice { get; set; }
    public int? ZikSellers { get; set; }
    public int? ZikAmazonDropshipListings { get; set; }

    // Terapeak 90 ngày (agent / extension tra)
    public DateTimeOffset? TerapeakAt { get; set; }
    public int? TerapeakSold { get; set; }
    public int? TerapeakPreviousSold { get; set; }
    public int? TerapeakSoldListings { get; set; }
    public int? TerapeakUnsoldListings { get; set; }
    public decimal? TerapeakSellThroughPercent { get; set; }
    public int? TerapeakSellers { get; set; }
    public decimal? TerapeakAveragePrice { get; set; }
    public decimal? TerapeakPriceChangePercent { get; set; }
    public decimal? TerapeakAverageShipping { get; set; }
    public decimal? TerapeakFreeShippingPercent { get; set; }
    public decimal? TerapeakRevenue { get; set; }
    public int? TerapeakActiveListings { get; set; }

    public int? Score { get; set; }
    public int? PreviousScore { get; set; }
    public ResearchHeat Heat { get; set; } = ResearchHeat.New;
    /// <summary>Lần đầu vào nhóm Hot — để biết keyword mới nổi.</summary>
    public DateTimeOffset? HotSince { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid? CreatedByUserId { get; set; }
    public Guid? CreatedByApiKeyId { get; set; }
    public string? CreatedByAgent { get; set; }
    public Guid? ReviewedByUserId { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
}

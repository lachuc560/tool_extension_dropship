namespace EbayManager.Api.Entities;

public enum ResearchSellerSource
{
    ZikTrending = 0, // DashboardInsight/TrendingeBaySeller
    Keyword = 1,     // nổi lên trong listing bán chạy của keyword nóng
    Manual = 2,
    Agent = 3,
    Explorer = 4     // shop đang dropship Amazon / Walmart thấy trong Product Explorer (bán ≥20/30 ngày)
}

/// <summary>Một shop eBay đang theo dõi bằng ZIK Competitor Research (không tính lượt). Quét lại: Hot 3 ngày, còn lại 10 ngày.</summary>
public class ResearchSeller
{
    public Guid Id { get; set; }
    /// <summary>Tên shop eBay, chữ thường — khóa duy nhất.</summary>
    public string SellerName { get; set; } = string.Empty;
    public ResearchSellerSource Source { get; set; }
    public string? SourceDetail { get; set; }
    public string? Reason { get; set; }
    public ResearchStatus Status { get; set; } = ResearchStatus.Active;
    public int Priority { get; set; }
    public DateTimeOffset NextRunAt { get; set; }
    public DateTimeOffset? LastRunAt { get; set; }
    public int RunCount { get; set; }
    public string? LastError { get; set; }

    public int? ActiveListings { get; set; }
    public decimal? SellThroughPercent { get; set; }
    /// <summary>Số món bán trong 30 ngày (ZIK quantitySold với dateRange 30).</summary>
    public int? QuantitySold { get; set; }
    public int? PreviousQuantitySold { get; set; }
    public decimal? TotalEarnings { get; set; }
    public decimal? AveragePrice { get; set; }
    public long? Feedback { get; set; }
    public string? CountryCode { get; set; }
    public bool IsAmazonDropship { get; set; }
    public bool IsWalmartDropship { get; set; }
    public bool IsAliDropship { get; set; }

    public int? Score { get; set; }
    public ResearchHeat Heat { get; set; } = ResearchHeat.New;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid? CreatedByUserId { get; set; }
    public Guid? CreatedByApiKeyId { get; set; }
    public string? CreatedByAgent { get; set; }
}

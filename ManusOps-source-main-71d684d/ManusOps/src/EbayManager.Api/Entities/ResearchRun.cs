namespace EbayManager.Api.Entities;

public enum ResearchRunSource
{
    ZikKeyword = 0,  // categoryResearch
    ZikSeller = 1,   // CompetitiorResearch/ebay/store-search
    Terapeak = 2,    // kết quả agent / extension trả
    ZikExplorer = 3  // một trang Product Explorer (một danh mục) — Sales = tổng bán 30 ngày của trang
}

/// <summary>
/// Lịch sử một lượt nghiên cứu (giữ vĩnh viễn — Minsu yêu cầu dữ liệu tồn tại lâu dài). Dùng cho biểu đồ, "đang lên", thống kê theo ngày.
/// Sales: ZikKeyword = tổng bán của listing ZIK trả; ZikSeller = bán 30 ngày của shop; Terapeak = bán 90 ngày.
/// </summary>
public class ResearchRun
{
    public Guid Id { get; set; }
    public ResearchRunSource Source { get; set; }
    public Guid? KeywordId { get; set; }
    public Guid? SellerId { get; set; }
    public DateTimeOffset RanAt { get; set; }
    /// <summary>Ngày UTC của RanAt — thống kê theo ngày đếm thẳng từ lịch sử (không cộng dồn bộ đếm nên không lệch khi chạy song song).</summary>
    public DateOnly Day { get; set; }

    public int? Sales { get; set; }
    public int? ListingsWithSales { get; set; }
    public int? ListingsReturned { get; set; }
    public long? TotalListings { get; set; }
    public int? Sellers { get; set; }
    public decimal? AveragePrice { get; set; }
    public decimal? SellThroughPercent { get; set; }
    public decimal? Revenue { get; set; }
    public int? AmazonDropshipListings { get; set; }
    public int? Score { get; set; }
    public int ItemsSaved { get; set; }
    public int ItemsCreated { get; set; }
    /// <summary>Tên khóa agent / "extension" đã trả kết quả Terapeak.</summary>
    public string? ReportedBy { get; set; }
}

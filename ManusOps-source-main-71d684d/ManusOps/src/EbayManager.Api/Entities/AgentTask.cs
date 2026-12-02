namespace EbayManager.Api.Entities;

public enum AgentTaskType
{
    Terapeak = 0,    // keyword → số bán 90 ngày trên Terapeak
    AmazonMatch = 1, // listing eBay (TrendingItem) → ASIN + giá Amazon
    Import = 2       // extension của người bấm "Chọn" mở trang Amazon / Walmart và nhập vào Kho nguồn (chỉ khóa extension của chính người đó)
}

public enum AgentTaskStatus
{
    Queued = 0,
    Leased = 1,
    Done = 2,
    Failed = 3
}

/// <summary>Việc giao cho agent (Muse / Grokbot) hoặc extension. Nhận việc = giữ chỗ 20 phút; quá hạn thì quay lại hàng; lỗi 3 lần thì dừng.</summary>
public class AgentTask
{
    public Guid Id { get; set; }
    public AgentTaskType Type { get; set; }
    public AgentTaskStatus Status { get; set; } = AgentTaskStatus.Queued;
    public int Priority { get; set; }
    public Guid? KeywordId { get; set; }
    public Guid? TrendingItemId { get; set; }
    /// <summary>Dữ liệu agent cần (keyword, tên listing, UPC…) — chụp lúc tạo việc.</summary>
    public string PayloadJson { get; set; } = "{}";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid? RequestedByUserId { get; set; }
    public Guid? LeasedByApiKeyId { get; set; }
    public string? LeasedBy { get; set; }
    public DateTimeOffset? LeaseUntil { get; set; }
    public int Attempts { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public string? CompletedBy { get; set; }
    public string? Error { get; set; }
    /// <summary>Khóa lạc quan: hai agent nhận cùng lúc thì chỉ một người giữ được việc.</summary>
    public Guid Version { get; set; } = Guid.NewGuid();
}

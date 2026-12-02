namespace EbayManager.Api.Entities;

/// <summary>Lô AI Studio làm hàng loạt (AI viết title + mô tả cho ≤ 50 sản phẩm) — chạy nền, kết quả là đề xuất chờ duyệt.</summary>
public class AiStudioBatch
{
    public Guid Id { get; set; }
    public Guid CreatedByUserId { get; set; }
    public bool Titles { get; set; } = true;
    public bool Descriptions { get; set; } = true;
    /// <summary>Queued / Running / Done / Canceled.</summary>
    public string Status { get; set; } = "Queued";
    public int Total { get; set; }
    public int Done { get; set; }
    public int Failed { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? FinishedAt { get; set; }
    public List<AiStudioBatchItem> Items { get; set; } = [];
}

public class AiStudioBatchItem
{
    public Guid Id { get; set; }
    public Guid BatchId { get; set; }
    public Guid ProductId { get; set; }
    public int Position { get; set; }
    /// <summary>Queued / Done / Failed.</summary>
    public string Status { get; set; } = "Queued";
    public string? Error { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
}

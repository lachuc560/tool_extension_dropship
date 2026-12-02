namespace EbayManager.Api.Entities;

/// <summary>
/// Ảnh chụp theo ngày UTC (giữ vĩnh viễn) những số không đếm lại được từ lịch sử — số keyword Hot đang Active.
/// Chỉ job quét (một luồng, DisableConcurrentExecution) ghi. Số lượt quét / sản phẩm mới đếm từ ResearchRuns.Day.
/// </summary>
public class ResearchDailyStat
{
    public DateOnly Day { get; set; }
    public int HotKeywords { get; set; }
    public int ActiveKeywords { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

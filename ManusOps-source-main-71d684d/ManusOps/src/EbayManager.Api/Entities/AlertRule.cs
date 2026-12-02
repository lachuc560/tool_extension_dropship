namespace EbayManager.Api.Entities;

public enum AlertChannel
{
    InApp = 0
}

/// <summary>
/// Quy tắc cảnh báo được engine đánh giá định kỳ và hiển thị trực tiếp trên website.
/// EventKey ví dụ: order.overdue, shop.disconnected, listing.push_failed, chat.sla_breach,
/// token.expiring, shop.sync_failed.
/// </summary>
public class AlertRule
{
    public Guid Id { get; set; }
    public Guid TeamId { get; set; }
    public string EventKey { get; set; } = string.Empty;
    public int? ThresholdHours { get; set; }
    public int? ThresholdCount { get; set; }
    public AlertChannel Channel { get; set; } = AlertChannel.InApp;
    public string Template { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

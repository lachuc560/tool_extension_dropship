namespace EbayManager.Api.Entities;

public enum AlertDeliveryStatus
{
    Detected = 0,
    Sent = 1,
    Failed = 2
}

/// <summary>
/// Một lần quy tắc cảnh báo khớp dữ liệu thật. Trạng thái đọc được lưu riêng theo người dùng
/// trong AlertReadReceipt; bản ghi này là nhật ký tín hiệu dùng chung cho team.
/// </summary>
public class AlertDelivery
{
    public Guid Id { get; set; }
    public Guid TeamId { get; set; }
    public Guid AlertRuleId { get; set; }
    public string EventKey { get; set; } = string.Empty;
    public AlertChannel Channel { get; set; }
    public string DedupeKey { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string? TargetUrl { get; set; }
    public string? LinkedEntityType { get; set; }
    public Guid? LinkedEntityId { get; set; }
    public AlertDeliveryStatus Status { get; set; } = AlertDeliveryStatus.Detected;
    public string? FailureReason { get; set; }
    public int AttemptCount { get; set; }
    public DateTimeOffset DetectedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? SentAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public ICollection<AlertReadReceipt> ReadReceipts { get; set; } = new List<AlertReadReceipt>();
}

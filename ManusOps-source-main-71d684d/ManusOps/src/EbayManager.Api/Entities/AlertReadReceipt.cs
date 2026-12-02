namespace EbayManager.Api.Entities;

/// <summary>
/// Trạng thái đọc của một cảnh báo trên website. Mỗi người dùng có trạng thái riêng,
/// vì vậy một thành viên đọc cảnh báo không làm mất dấu cảnh báo của người khác.
/// </summary>
public class AlertReadReceipt
{
    public Guid Id { get; set; }
    public Guid AlertDeliveryId { get; set; }
    public AlertDelivery AlertDelivery { get; set; } = null!;
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public DateTimeOffset ReadAt { get; set; } = DateTimeOffset.UtcNow;
}

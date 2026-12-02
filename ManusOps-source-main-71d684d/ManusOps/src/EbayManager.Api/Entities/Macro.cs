namespace EbayManager.Api.Entities;

/// <summary>
/// Câu trả lời mẫu cho chat — hỗ trợ biến {buyer_name} {order_id} {item_id} {item_title} {store}
/// (thay thế ở frontend trước khi gửi, nhân viên luôn sửa được).
/// </summary>
public class Macro
{
    public Guid Id { get; set; }
    public Guid TeamId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public Guid? CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

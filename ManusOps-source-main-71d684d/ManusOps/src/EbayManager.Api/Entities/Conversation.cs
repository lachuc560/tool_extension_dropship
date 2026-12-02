namespace EbayManager.Api.Entities;

public enum ConversationState
{
    Open = 0,          // Mở — cần xử lý
    WaitingBuyer = 1,  // Đang chờ khách
    Done = 2           // Đã xong
}

public enum ConversationKind
{
    Member = 0, // Tin nhắn người mua — CSKH, có SLA
    Ebay = 1    // Thư hệ thống từ eBay — chỉ đọc, không SLA, không trả lời
}

public class Conversation
{
    public Guid Id { get; set; }
    public Guid TeamId { get; set; }
    public Guid EbayAccountId { get; set; }
    public EbayAccount EbayAccount { get; set; } = null!;
    public string? ExternalConversationId { get; set; }
    public string BuyerUsername { get; set; } = string.Empty;
    public string? ItemId { get; set; }
    // Tên + ảnh listing (ItemId) đã tra được — để danh sách hiện sản phẩm ngay, không phụ thuộc đơn hàng hay gọi eBay lúc mở. Sync điền dần.
    public string? ItemTitle { get; set; }
    public string? ItemImageUrl { get; set; }
    public bool Unread { get; set; } = true;
    public DateTimeOffset LastMessageAt { get; set; } = DateTimeOffset.UtcNow;

    public ConversationKind Kind { get; set; } = ConversationKind.Member;

    // CSKH: trạng thái xử lý + người phụ trách + mốc SLA phản hồi
    public ConversationState State { get; set; } = ConversationState.Open;
    public Guid? AssigneeUserId { get; set; }
    public User? Assignee { get; set; }
    public DateTimeOffset? LastInboundAt { get; set; }
    public DateTimeOffset? LastOutboundAt { get; set; }

    public ICollection<InboxMessage> Messages { get; set; } = new List<InboxMessage>();
}

namespace EbayManager.Api.Entities;

public class InboxMessage
{
    public Guid Id { get; set; }
    public Guid ConversationId { get; set; }
    public Conversation Conversation { get; set; } = null!;
    public string ExternalMessageId { get; set; } = string.Empty;
    public string Direction { get; set; } = "Inbound";
    public string Body { get; set; } = string.Empty;
    public DateTimeOffset SentAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid? SenderUserId { get; set; }
}

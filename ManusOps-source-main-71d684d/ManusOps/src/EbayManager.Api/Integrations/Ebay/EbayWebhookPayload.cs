using System.Text.Json;

namespace EbayManager.Api.Integrations.Ebay;

public sealed class EbayInboxNotification
{
    public string NotificationId { get; init; } = string.Empty;
    public string Topic { get; init; } = string.Empty;
    public string MessageId { get; init; } = string.Empty;
    public string ConversationId { get; init; } = string.Empty;
    public string MessageBody { get; init; } = string.Empty;
    public string SenderUserName { get; init; } = string.Empty;
    public string RecipientUserName { get; init; } = string.Empty;
    public string? ListingId { get; init; }
    public DateTimeOffset EventDate { get; init; } = DateTimeOffset.UtcNow;

    public static bool TryParse(JsonElement root, out EbayInboxNotification notification, out string error)
    {
        notification = null!;
        error = string.Empty;
        if (root.ValueKind != JsonValueKind.Object)
        {
            error = "Webhook eBay không phải JSON object.";
            return false;
        }

        var topic = ReadString(root, "metadata", "topic") ?? ReadString(root, "topic");
        var notificationNode = root.TryGetProperty("notification", out var nested) && nested.ValueKind == JsonValueKind.Object
            ? nested
            : root;
        var notificationId = ReadString(notificationNode, "notificationId") ?? ReadString(root, "notificationId");
        if (string.IsNullOrWhiteSpace(notificationId) || string.IsNullOrWhiteSpace(topic))
        {
            error = "Thiếu metadata.topic hoặc notification.notificationId.";
            return false;
        }

        var data = notificationNode.TryGetProperty("data", out var dataEl) && dataEl.ValueKind == JsonValueKind.Object
            ? dataEl
            : default;
        var messageId = ReadString(data, "messageId");
        var conversationId = ReadString(data, "conversationId");
        var body = ReadString(data, "messageBody") ?? ReadString(data, "messageText") ?? string.Empty;
        var sender = ReadString(data, "senderUserName") ?? ReadString(data, "senderUsername");
        var recipient = ReadString(data, "recipientUserName") ?? ReadString(data, "recipientUsername");
        if (string.IsNullOrWhiteSpace(messageId)
            || string.IsNullOrWhiteSpace(conversationId)
            || string.IsNullOrWhiteSpace(sender)
            || string.IsNullOrWhiteSpace(recipient))
        {
            error = "Thiếu notification.data.messageId/conversationId/senderUserName/recipientUserName.";
            return false;
        }

        var eventDate = DateTimeOffset.UtcNow;
        if (ReadString(notificationNode, "eventDate") is string raw && DateTimeOffset.TryParse(raw, out var parsed))
        {
            eventDate = parsed;
        }

        notification = new EbayInboxNotification
        {
            NotificationId = notificationId.Trim(),
            Topic = topic.Trim(),
            MessageId = messageId.Trim(),
            ConversationId = conversationId.Trim(),
            MessageBody = body.Trim(),
            SenderUserName = sender.Trim(),
            RecipientUserName = recipient.Trim(),
            ListingId = ReadString(data, "listingId") ?? ReadString(data, "itemId"),
            EventDate = eventDate
        };
        return true;
    }

    private static string? ReadString(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    private static string? ReadString(JsonElement element, string parent, string name)
    {
        if (element.ValueKind != JsonValueKind.Object
            || !element.TryGetProperty(parent, out var nested)
            || nested.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return ReadString(nested, name);
    }
}

using System.Text.Json;
using EbayManager.Api.Integrations.Ebay;

namespace EbayManager.Api.Tests;

public class EbayWebhookPayloadTests
{
    [Fact]
    public void Parses_official_notification_envelope()
    {
        var json = TestWebhookSigner.InboxPayload("n-1", "m-1", "c-1", "buyer1", "seller1", "Need this in blue", "12345");
        using var doc = JsonDocument.Parse(json);
        Assert.True(EbayInboxNotification.TryParse(doc.RootElement, out var notification, out var error));
        Assert.Equal("", error);
        Assert.Equal("n-1", notification.NotificationId);
        Assert.Equal("COMMERCE_INBOX", notification.Topic);
        Assert.Equal("m-1", notification.MessageId);
        Assert.Equal("c-1", notification.ConversationId);
        Assert.Equal("buyer1", notification.SenderUserName);
        Assert.Equal("seller1", notification.RecipientUserName);
        Assert.Equal("Need this in blue", notification.MessageBody);
        Assert.Equal("12345", notification.ListingId);
    }

    [Fact]
    public void Rejects_flat_legacy_payload()
    {
        using var doc = JsonDocument.Parse("""{"eventId":"x","buyerUsername":"sam","message":"hi"}""");
        Assert.False(EbayInboxNotification.TryParse(doc.RootElement, out _, out var error));
        Assert.Contains("notificationId", error);
    }
}

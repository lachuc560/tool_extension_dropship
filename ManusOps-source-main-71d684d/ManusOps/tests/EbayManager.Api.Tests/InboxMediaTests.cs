using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using EbayManager.Api.Common.Text;
using EbayManager.Api.Data;
using EbayManager.Api.Features.Inbox;
using EbayManager.Api.Integrations.Ebay;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EbayManager.Api.Tests;

/// <summary>
/// T3: tệp eBay đi trọn luồng API → DB → DTO mà không tải hoặc lưu nội dung tệp.
/// Lớp riêng để dùng DB riêng với các kiểm thử inbox khác.
/// </summary>
public class InboxMediaTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public InboxMediaTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Ebay_client_maps_message_media_fields()
    {
        const string json = """
            {
              "conversations": [
                {
                  "conversationId": "conv-map-media",
                  "messages": [
                    {
                      "messageId": "message-map-media",
                      "messageBody": "Please see the attachments",
                      "createdDate": "2026-09-04T10:00:00Z",
                      "messageMedia": [
                        {
                          "mediaName": "damage photo.jpg",
                          "mediaType": "IMAGE",
                          "mediaUrl": "https://i.ebayimg.com/images/damage.jpg"
                        },
                        {
                          "mediaName": "evidence.pdf",
                          "mediaType": "PDF",
                          "mediaUrl": "https://api.ebay.com/media/evidence.pdf"
                        }
                      ]
                    }
                  ]
                }
              ]
            }
            """;
        var client = new EbaySellClient(
            new HttpClient(new JsonHandler(json)),
            Options.Create(new EbayAuthOptions()),
            NullLogger<EbaySellClient>.Instance);

        var page = await client.GetConversationsAsync("test-token", "FROM_MEMBERS", null, 50, CancellationToken.None);

        var media = Assert.Single(Assert.Single(page.Conversations).Messages).MediaUrls;
        Assert.Collection(
            media,
            item =>
            {
                Assert.Equal("IMAGE", item.Type);
                Assert.Equal("https://i.ebayimg.com/images/damage.jpg", item.Url);
                Assert.Equal("damage photo.jpg", item.Name);
            },
            item =>
            {
                Assert.Equal("PDF", item.Type);
                Assert.Equal("https://api.ebay.com/media/evidence.pdf", item.Url);
                Assert.Equal("evidence.pdf", item.Name);
            });
    }

    [Fact]
    public async Task Inbox_detail_extracts_safe_media_and_keeps_preview_clean()
    {
        var (client, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var suffix = Guid.NewGuid().ToString("N");
        var externalConversationId = $"conv-media-{suffix}";
        var longName = new string('x', 130) + ".jpg";
        _factory.FakeSell.AddMessage(new RemoteMessage
        {
            ConversationId = externalConversationId,
            MessageId = $"message-media-{suffix}",
            SenderUsername = $"buyer-{suffix[..8]}",
            RecipientUsername = "sandbox_seller",
            Body = "<!DOCTYPE html><html><body><p>Ảnh lỗi ở tay áo</p></body></html>",
            SentAt = DateTimeOffset.UtcNow.AddMinutes(-5),
            MediaUrls =
            [
                ("IMAGE", "https://i.ebayimg.com/images/damage.jpg", longName),
                ("PDF", "https://api.ebay.com/media/evidence.pdf", "evidence.pdf"),
                ("IMAGE", "javascript:alert(1)", "unsafe.jpg")
            ]
        });

        await SyncAccountAsync(accountId);

        Guid conversationId;
        using (var arrange = _factory.Services.CreateScope())
        {
            var db = arrange.ServiceProvider.GetRequiredService<AppDbContext>();
            var stored = await db.InboxMessages
                .Include(m => m.Conversation)
                .SingleAsync(m => m.Conversation.EbayAccountId == accountId
                    && m.Conversation.ExternalConversationId == externalConversationId);
            conversationId = stored.ConversationId;
            Assert.Contains("[media:IMAGE] https://i.ebayimg.com/images/damage.jpg", stored.Body);
            Assert.Contains("[media:PDF] https://api.ebay.com/media/evidence.pdf", stored.Body);
            Assert.Contains(longName[..120], stored.Body);
            Assert.DoesNotContain(longName, stored.Body);
            Assert.DoesNotContain("javascript:", stored.Body);
            Assert.Contains("[media:IMAGE]", HtmlText.ToPlainText(stored.Body));

            // Marker giả lập dữ liệu cũ/không tin cậy: parser phải bỏ khỏi Body nhưng không biến thành link.
            stored.Body += "\n[media:IMAGE] javascript:alert(1)\tunsafe.jpg";
            await db.SaveChangesAsync();
        }

        var detail = await client.GetFromJsonAsync<JsonElement>($"/api/inbox/{conversationId}");
        Assert.True(detail.GetProperty("lastMessageHasMedia").GetBoolean());
        var message = Assert.Single(detail.GetProperty("messages").EnumerateArray());
        Assert.Equal("Ảnh lỗi ở tay áo", message.GetProperty("body").GetString());
        Assert.DoesNotContain("[media:", message.GetProperty("body").GetString());
        var media = message.GetProperty("media").EnumerateArray().ToList();
        Assert.Equal(2, media.Count);
        Assert.Equal("IMAGE", media[0].GetProperty("type").GetString());
        Assert.Equal("https://i.ebayimg.com/images/damage.jpg", media[0].GetProperty("url").GetString());
        Assert.Equal(longName[..120], media[0].GetProperty("name").GetString());
        Assert.Equal("PDF", media[1].GetProperty("type").GetString());
        Assert.Equal("evidence.pdf", media[1].GetProperty("name").GetString());

        var list = await client.GetFromJsonAsync<JsonElement>("/api/inbox");
        var conversation = list.EnumerateArray().Single(c => c.GetProperty("id").GetGuid() == conversationId);
        Assert.True(conversation.GetProperty("lastMessageHasMedia").GetBoolean());
        Assert.Contains("Ảnh lỗi ở tay áo", conversation.GetProperty("lastMessagePreview").GetString());
        Assert.DoesNotContain("[media:", conversation.GetProperty("lastMessagePreview").GetString());
    }

    [Fact]
    public async Task Image_only_message_returns_empty_body_and_media()
    {
        var (client, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var suffix = Guid.NewGuid().ToString("N");
        var externalConversationId = $"conv-image-only-{suffix}";
        _factory.FakeSell.AddMessage(new RemoteMessage
        {
            ConversationId = externalConversationId,
            MessageId = $"message-image-only-{suffix}",
            SenderUsername = $"buyer-{suffix[..8]}",
            RecipientUsername = "sandbox_seller",
            Body = string.Empty,
            SentAt = DateTimeOffset.UtcNow.AddMinutes(-4),
            MediaUrls = [("IMAGE", "https://i.ebayimg.com/images/only.jpg", "only.jpg")]
        });

        await SyncAccountAsync(accountId);

        using var lookup = _factory.Services.CreateScope();
        var conversationId = await lookup.ServiceProvider.GetRequiredService<AppDbContext>().Conversations
            .Where(c => c.EbayAccountId == accountId && c.ExternalConversationId == externalConversationId)
            .Select(c => c.Id)
            .SingleAsync();
        var detail = await client.GetFromJsonAsync<JsonElement>($"/api/inbox/{conversationId}");
        var message = Assert.Single(detail.GetProperty("messages").EnumerateArray());
        Assert.Equal(string.Empty, message.GetProperty("body").GetString());
        Assert.Single(message.GetProperty("media").EnumerateArray());
    }

    private async Task SyncAccountAsync(Guid accountId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var account = await db.EbayAccounts.SingleAsync(a => a.Id == accountId);
        await scope.ServiceProvider.GetRequiredService<InboxService>()
            .SyncAccountAsync(account, CancellationToken.None);
    }

    private sealed class JsonHandler(string json) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
    }
}

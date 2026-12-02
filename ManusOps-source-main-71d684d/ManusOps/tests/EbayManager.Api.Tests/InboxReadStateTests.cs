using System.Net;
using System.Text;
using EbayManager.Api.Data;
using EbayManager.Api.Features.Inbox;
using EbayManager.Api.Hubs;
using EbayManager.Api.Integrations.Ebay;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EbayManager.Api.Tests;

/// <summary>
/// T2: trạng thái đã đọc từ eBay phải là nguồn sự thật cho cờ Chưa đọc trong app.
/// Lớp riêng để dùng DB riêng với các kiểm thử inbox khác.
/// </summary>
public class InboxReadStateTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public InboxReadStateTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Ebay_client_maps_message_read_status_and_conversation_unread_count()
    {
        const string json = """
            {
              "conversations": [
                {
                  "conversationId": "conv-map-read",
                  "conversationType": "FROM_MEMBERS",
                  "unreadCount": 0,
                  "messages": [
                    {
                      "messageId": "message-map-read",
                      "senderUsername": "buyer-map",
                      "recipientUsername": "sandbox_seller",
                      "messageBody": "Already read",
                      "createdDate": "2026-09-04T10:00:00Z",
                      "readStatus": true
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

        var conversation = Assert.Single(page.Conversations);
        Assert.Equal(0, conversation.UnreadCount);
        Assert.Equal(true, Assert.Single(conversation.Messages).ReadOnEbay);
    }

    [Fact]
    public async Task Ebay_client_keeps_read_fields_null_when_ebay_returns_null_or_omits_them()
    {
        const string json = """
            {
              "conversations": [
                {
                  "conversationId": "conv-map-null-read",
                  "conversationType": "FROM_MEMBERS",
                  "unreadCount": null,
                  "messages": [
                    {
                      "messageId": "message-map-null-read",
                      "senderUsername": "buyer-map",
                      "recipientUsername": "sandbox_seller",
                      "messageBody": "No read status",
                      "createdDate": "2026-09-04T10:00:00Z"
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

        var conversation = Assert.Single(page.Conversations);
        Assert.Null(conversation.UnreadCount);
        Assert.Null(Assert.Single(conversation.Messages).ReadOnEbay);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(null, true)]
    public async Task Inbound_message_uses_ebay_read_status_for_unread_flag(bool? readOnEbay, bool expectedUnread)
    {
        var (_, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var suffix = Guid.NewGuid().ToString("N");
        var externalConversationId = $"conv-read-state-{suffix}";
        _factory.FakeSell.AddMessage(new RemoteMessage
        {
            ConversationId = externalConversationId,
            MessageId = $"message-read-state-{suffix}",
            SenderUsername = $"buyer-{suffix[..8]}",
            RecipientUsername = "sandbox_seller",
            Body = "Question already handled on eBay",
            SentAt = DateTimeOffset.UtcNow.AddMinutes(-5),
            ReadOnEbay = readOnEbay
        });

        await SyncAccountAsync(accountId);

        using var verify = _factory.Services.CreateScope();
        var conversation = await verify.ServiceProvider.GetRequiredService<AppDbContext>().Conversations
            .SingleAsync(c => c.EbayAccountId == accountId && c.ExternalConversationId == externalConversationId);
        Assert.Equal(expectedUnread, conversation.Unread);
    }

    [Fact]
    public async Task Zero_ebay_unread_count_clears_existing_conversation_without_new_message()
    {
        var (_, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var suffix = Guid.NewGuid().ToString("N");
        var externalConversationId = $"conv-zero-unread-{suffix}";
        var externalMessageId = $"message-zero-unread-{suffix}";
        _factory.FakeSell.AddMessage(new RemoteMessage
        {
            ConversationId = externalConversationId,
            MessageId = externalMessageId,
            SenderUsername = $"buyer-{suffix[..8]}",
            RecipientUsername = "sandbox_seller",
            Body = "Read this on Seller Hub later",
            SentAt = DateTimeOffset.UtcNow.AddHours(-1),
            ReadOnEbay = null
        });
        await SyncAccountAsync(accountId);

        _factory.FakeSell.ReturnConversationWithoutMessages(externalConversationId);
        _factory.FakeSell.SetConversationUnreadCount(externalConversationId, 0);
        var detailCallsBefore = _factory.FakeSell.GetConversationMessagesCalls;
        var realtime = new RecordingRealtimeNotifier();
        await SyncAccountAsync(accountId, realtime);

        using var verify = _factory.Services.CreateScope();
        var conversation = await verify.ServiceProvider.GetRequiredService<AppDbContext>().Conversations
            .Include(c => c.Messages)
            .SingleAsync(c => c.EbayAccountId == accountId && c.ExternalConversationId == externalConversationId);
        Assert.False(conversation.Unread);
        Assert.Single(conversation.Messages, m => m.ExternalMessageId == externalMessageId);
        Assert.Equal(detailCallsBefore, _factory.FakeSell.GetConversationMessagesCalls);
        Assert.Equal(1, realtime.InboxUpdatedCalls);
    }

    private async Task SyncAccountAsync(Guid accountId, IRealtimeNotifier? realtime = null)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var account = await db.EbayAccounts.SingleAsync(a => a.Id == accountId);
        var service = realtime is null
            ? scope.ServiceProvider.GetRequiredService<InboxService>()
            : ActivatorUtilities.CreateInstance<InboxService>(scope.ServiceProvider, realtime);
        await service.SyncAccountAsync(account, CancellationToken.None);
    }

    private sealed class RecordingRealtimeNotifier : IRealtimeNotifier
    {
        public int InboxUpdatedCalls { get; private set; }

        public Task ListingUpdated(Guid teamId, object payload, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task OrderUpdated(Guid teamId, object payload, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task AlertUpdated(Guid teamId, object payload, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task TaskUpdated(Guid teamId, object payload, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task InboxUpdated(Guid teamId, object payload, CancellationToken cancellationToken)
        {
            InboxUpdatedCalls++;
            return Task.CompletedTask;
        }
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

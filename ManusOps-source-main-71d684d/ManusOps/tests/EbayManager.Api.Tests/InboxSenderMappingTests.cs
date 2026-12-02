using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Inbox;
using EbayManager.Api.Integrations.Ebay;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

/// <summary>
/// Lỗi thật 2026-09-04 (LOI-CAN-SUA-20260904.md, S2): eBay trả senderUsername/recipientUsername, app đọc sai tên trường
/// nên mọi tin thành Inbound, tên khách rỗng và mọi khách bị gộp vào một hội thoại. Lớp riêng để dùng DB riêng.
/// </summary>
public class InboxSenderMappingTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public InboxSenderMappingTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Messages_sent_by_the_store_on_ebay_are_outbound_and_the_buyer_is_the_other_party()
    {
        var (_, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var now = DateTimeOffset.UtcNow;
        // Khách hỏi trước, cửa hàng trả lời ngay trên eBay (không qua app), rồi khách hỏi tiếp — eBay trả tin mới nhất trước.
        _factory.FakeSell.AddMessage(new RemoteMessage
        {
            ConversationId = "conv-sender", MessageId = "s-3", SenderUsername = "ann", RecipientUsername = "sandbox_seller",
            BuyerUsername = string.Empty, ItemId = "item-9", Body = "Did you ship?", SentAt = now.AddMinutes(-1)
        });
        _factory.FakeSell.AddMessage(new RemoteMessage
        {
            ConversationId = "conv-sender", MessageId = "s-2", SenderUsername = "sandbox_seller", RecipientUsername = "ann",
            BuyerUsername = string.Empty, ItemId = "item-9", Body = "Your tracking is 123", SentAt = now.AddMinutes(-30)
        });
        _factory.FakeSell.AddMessage(new RemoteMessage
        {
            ConversationId = "conv-sender", MessageId = "s-1", SenderUsername = "ann", RecipientUsername = "sandbox_seller",
            BuyerUsername = string.Empty, ItemId = "item-9", Body = "Hello", SentAt = now.AddHours(-2)
        });

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var account = await db.EbayAccounts.FirstAsync(a => a.Id == accountId);
            await scope.ServiceProvider.GetRequiredService<InboxService>().SyncAccountAsync(account, CancellationToken.None);
        }

        using var verify = _factory.Services.CreateScope();
        var verifyDb = verify.ServiceProvider.GetRequiredService<AppDbContext>();
        var conversation = await verifyDb.Conversations.Include(c => c.Messages)
            .SingleAsync(c => c.EbayAccountId == accountId && c.ExternalConversationId == "conv-sender");

        Assert.Equal("ann", conversation.BuyerUsername);
        Assert.Equal(ConversationKind.Member, conversation.Kind);
        Assert.Equal(
            "s-3:Inbound|s-2:Outbound|s-1:Inbound",
            string.Join("|", conversation.Messages.OrderByDescending(m => m.SentAt).Select(m => $"{m.ExternalMessageId}:{m.Direction}")));
        Assert.Equal(2, conversation.Messages.Count(m => m.Direction == "Inbound"));
        Assert.Equal(1, conversation.Messages.Count(m => m.Direction == "Outbound"));
        Assert.Equal(now.AddMinutes(-30), conversation.LastOutboundAt);
        Assert.Equal(now.AddMinutes(-1), conversation.LastInboundAt);
        // Mốc tin gần nhất là tin MỚI nhất dù eBay trả theo thứ tự mới → cũ.
        Assert.Equal(now.AddMinutes(-1), conversation.LastMessageAt);
        // Khách hỏi sau khi cửa hàng trả lời → vẫn chờ mình xử lý.
        Assert.Equal(ConversationState.Open, conversation.State);
        Assert.True(conversation.Unread);
    }

    [Fact]
    public async Task Store_reply_after_the_last_buyer_message_moves_the_conversation_to_waiting_buyer()
    {
        var (_, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var now = DateTimeOffset.UtcNow;
        _factory.FakeSell.AddMessage(new RemoteMessage
        {
            ConversationId = "conv-replied", MessageId = "r-2", SenderUsername = "sandbox_seller", RecipientUsername = "bob",
            ItemId = "item-7", Body = "Shipped today", SentAt = now.AddMinutes(-5)
        });
        _factory.FakeSell.AddMessage(new RemoteMessage
        {
            ConversationId = "conv-replied", MessageId = "r-1", SenderUsername = "bob", RecipientUsername = "sandbox_seller",
            ItemId = "item-7", Body = "When will you ship", SentAt = now.AddHours(-1)
        });

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var account = await db.EbayAccounts.FirstAsync(a => a.Id == accountId);
            await scope.ServiceProvider.GetRequiredService<InboxService>().SyncAccountAsync(account, CancellationToken.None);
        }

        using var verify = _factory.Services.CreateScope();
        var conversation = await verify.ServiceProvider.GetRequiredService<AppDbContext>().Conversations.Include(c => c.Messages)
            .SingleAsync(c => c.EbayAccountId == accountId && c.ExternalConversationId == "conv-replied");
        Assert.Equal("bob", conversation.BuyerUsername);
        Assert.Equal(
            "r-2:Outbound|r-1:Inbound",
            string.Join("|", conversation.Messages.OrderByDescending(m => m.SentAt).Select(m => $"{m.ExternalMessageId}:{m.Direction}")));
        Assert.Equal(ConversationState.WaitingBuyer, conversation.State);
        Assert.Equal(now.AddMinutes(-5), conversation.LastMessageAt);
    }
}

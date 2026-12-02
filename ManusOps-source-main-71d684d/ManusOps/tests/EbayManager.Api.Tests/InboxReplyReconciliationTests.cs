using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Inbox;
using EbayManager.Api.Integrations.Ebay;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

/// <summary>
/// Lỗi thật 2026-09-04 (T1): tin gửi từ app có id local, rồi bị tạo thêm lần nữa khi eBay trả về id thật.
/// Lớp riêng để dùng DB riêng với các kiểm thử inbox khác.
/// </summary>
public class InboxReplyReconciliationTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public InboxReplyReconciliationTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task App_reply_is_reconciled_with_the_matching_ebay_outbound_message()
    {
        var context = await CreateConversationAndReplyAsync("  Shipping \n\t today  ");
        var ebaySentAt = context.LocalSentAt.AddMinutes(2);
        _factory.FakeSell.AddMessage(new RemoteMessage
        {
            ConversationId = context.ExternalConversationId,
            MessageId = "ebay-real-1",
            SenderUsername = "sandbox_seller",
            RecipientUsername = context.BuyerUsername,
            ItemId = "item-reply",
            Body = "SHIPPING    TODAY",
            SentAt = ebaySentAt
        });

        await SyncAccountAsync(context.AccountId);

        using var verify = _factory.Services.CreateScope();
        var conversation = await verify.ServiceProvider.GetRequiredService<AppDbContext>().Conversations
            .Include(c => c.Messages)
            .SingleAsync(c => c.Id == context.ConversationId);
        var outbound = Assert.Single(conversation.Messages, m => m.Direction == "Outbound");
        Assert.Equal("ebay-real-1", outbound.ExternalMessageId);
        Assert.Equal(ebaySentAt, outbound.SentAt);
        Assert.Equal(ebaySentAt, conversation.LastMessageAt);
        Assert.Equal(context.LocalSentAt, conversation.LastOutboundAt);
        Assert.Equal(ConversationState.WaitingBuyer, conversation.State);
    }

    [Fact]
    public async Task App_reply_is_reconciled_when_ebay_outbound_message_has_media()
    {
        var context = await CreateConversationAndReplyAsync("Shipping today");
        _factory.FakeSell.AddMessage(new RemoteMessage
        {
            ConversationId = context.ExternalConversationId,
            MessageId = "ebay-real-with-media",
            SenderUsername = "sandbox_seller",
            RecipientUsername = context.BuyerUsername,
            ItemId = "item-reply",
            Body = "Shipping today",
            SentAt = context.LocalSentAt.AddMinutes(2),
            MediaUrls = [("IMAGE", "https://i.ebayimg.com/images/shipping.jpg", "shipping.jpg")]
        });

        await SyncAccountAsync(context.AccountId);

        using var verify = _factory.Services.CreateScope();
        var outbound = Assert.Single(await verify.ServiceProvider.GetRequiredService<AppDbContext>().InboxMessages
            .Where(m => m.ConversationId == context.ConversationId && m.Direction == "Outbound")
            .ToListAsync());
        Assert.Equal("ebay-real-with-media", outbound.ExternalMessageId);
        Assert.Contains("[media:IMAGE] https://i.ebayimg.com/images/shipping.jpg", outbound.Body);
    }

    [Theory]
    [InlineData("A different reply", 2)]
    [InlineData("Shipping today", 11)]
    public async Task Non_matching_ebay_outbound_message_is_stored_separately(string ebayBody, int minutesAfterLocal)
    {
        var context = await CreateConversationAndReplyAsync("Shipping today");
        var realMessageId = $"ebay-separate-{Guid.NewGuid():N}";
        _factory.FakeSell.AddMessage(new RemoteMessage
        {
            ConversationId = context.ExternalConversationId,
            MessageId = realMessageId,
            SenderUsername = "sandbox_seller",
            RecipientUsername = context.BuyerUsername,
            ItemId = "item-reply",
            Body = ebayBody,
            SentAt = context.LocalSentAt.AddMinutes(minutesAfterLocal)
        });

        await SyncAccountAsync(context.AccountId);

        using var verify = _factory.Services.CreateScope();
        var messages = await verify.ServiceProvider.GetRequiredService<AppDbContext>().InboxMessages
            .Where(m => m.ConversationId == context.ConversationId && m.Direction == "Outbound")
            .OrderBy(m => m.SentAt)
            .ToListAsync();
        Assert.Equal(2, messages.Count);
        Assert.Contains(messages, m => m.ExternalMessageId.StartsWith("local-", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.ExternalMessageId == realMessageId);
    }

    private async Task<ReplyContext> CreateConversationAndReplyAsync(string body)
    {
        var (_, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var suffix = Guid.NewGuid().ToString("N");
        var externalConversationId = $"conv-reply-{suffix}";
        var buyerUsername = $"buyer-{suffix[..8]}";
        _factory.FakeSell.AddMessage(new RemoteMessage
        {
            ConversationId = externalConversationId,
            MessageId = $"buyer-message-{suffix}",
            SenderUsername = buyerUsername,
            RecipientUsername = "sandbox_seller",
            ItemId = "item-reply",
            Body = "When will this ship?",
            SentAt = DateTimeOffset.UtcNow.AddHours(-1)
        });

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var account = await db.EbayAccounts.SingleAsync(a => a.Id == accountId);
        var inbox = scope.ServiceProvider.GetRequiredService<InboxService>();
        await inbox.SyncAccountAsync(account, CancellationToken.None);

        var conversation = await db.Conversations.SingleAsync(c =>
            c.EbayAccountId == accountId && c.ExternalConversationId == externalConversationId);
        var actor = await db.Users.SingleAsync(u => u.Email == CustomWebAppFactory.AdminEmail);
        await inbox.ReplyAsync(actor, conversation.Id, body, CancellationToken.None);

        var local = await db.InboxMessages.SingleAsync(m =>
            m.ConversationId == conversation.Id
            && m.Direction == "Outbound"
            && m.ExternalMessageId.StartsWith("local-"));
        return new ReplyContext(accountId, conversation.Id, externalConversationId, buyerUsername, local.SentAt);
    }

    private async Task SyncAccountAsync(Guid accountId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var account = await db.EbayAccounts.SingleAsync(a => a.Id == accountId);
        await scope.ServiceProvider.GetRequiredService<InboxService>().SyncAccountAsync(account, CancellationToken.None);
    }

    private sealed record ReplyContext(
        Guid AccountId,
        Guid ConversationId,
        string ExternalConversationId,
        string BuyerUsername,
        DateTimeOffset LocalSentAt);
}

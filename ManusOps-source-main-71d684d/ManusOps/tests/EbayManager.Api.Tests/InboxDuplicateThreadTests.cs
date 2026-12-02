using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Inbox;
using EbayManager.Api.Integrations.Ebay;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

/// <summary>
/// Lỗi thật 2026-09-05 (LOI-CAN-SUA-20260904.md, L18): production ném 23505 trên chỉ mục duy nhất (cửa hàng, người mua, item)
/// vì eBay trả hai conversationId khác nhau cho cùng người mua + item trong một lượt đồng bộ → cả lượt không ghi được, hộp thư trống.
/// Lớp riêng để dùng DB riêng.
/// </summary>
public class InboxDuplicateThreadTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public InboxDuplicateThreadTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Two_ebay_threads_for_the_same_buyer_and_item_become_two_conversations_in_one_sync()
    {
        var (_, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var now = DateTimeOffset.UtcNow;
        _factory.FakeSell.AddMessage(new RemoteMessage
        {
            ConversationId = "thread-a", MessageId = "a-1", SenderUsername = "bob", RecipientUsername = "sandbox_seller",
            ItemId = "item-77", Body = "Is this still available?", SentAt = now.AddHours(-3)
        });
        _factory.FakeSell.AddMessage(new RemoteMessage
        {
            ConversationId = "thread-b", MessageId = "b-1", SenderUsername = "bob", RecipientUsername = "sandbox_seller",
            ItemId = "item-77", Body = "Never mind, ordered. When does it ship?", SentAt = now.AddMinutes(-10)
        });

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var account = await db.EbayAccounts.FirstAsync(a => a.Id == accountId);
            await scope.ServiceProvider.GetRequiredService<InboxService>().SyncAccountAsync(account, CancellationToken.None);
        }

        using var verify = _factory.Services.CreateScope();
        var verifyDb = verify.ServiceProvider.GetRequiredService<AppDbContext>();
        var threads = await verifyDb.Conversations.Include(c => c.Messages)
            .Where(c => c.EbayAccountId == accountId && c.BuyerUsername == "bob" && c.ItemId == "item-77")
            .OrderBy(c => c.ExternalConversationId)
            .ToListAsync();
        Assert.Equal(["thread-a", "thread-b"], threads.Select(c => c.ExternalConversationId).ToArray());
        Assert.All(threads, thread => Assert.Single(thread.Messages));
    }

    [Fact]
    public async Task A_legacy_conversation_without_external_id_is_adopted_instead_of_duplicated()
    {
        var (_, teamId, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var now = DateTimeOffset.UtcNow;
        Guid legacyId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var legacy = new Conversation
            {
                Id = Guid.NewGuid(), TeamId = teamId, EbayAccountId = accountId, ExternalConversationId = null,
                BuyerUsername = "carol", ItemId = "item-55", Kind = ConversationKind.Member, LastMessageAt = now.AddDays(-2)
            };
            legacy.Messages.Add(new InboxMessage
            {
                Id = Guid.NewGuid(), ConversationId = legacy.Id, ExternalMessageId = "old-1", Direction = "Inbound",
                Body = "Old question", SentAt = now.AddDays(-2)
            });
            db.Conversations.Add(legacy);
            await db.SaveChangesAsync();
            legacyId = legacy.Id;
        }

        _factory.FakeSell.AddMessage(new RemoteMessage
        {
            ConversationId = "thread-carol", MessageId = "c-2", SenderUsername = "carol", RecipientUsername = "sandbox_seller",
            ItemId = "item-55", Body = "Any update?", SentAt = now.AddMinutes(-5)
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
            .SingleAsync(c => c.EbayAccountId == accountId && c.BuyerUsername == "carol" && c.ItemId == "item-55");
        Assert.Equal(legacyId, conversation.Id);
        Assert.Equal("thread-carol", conversation.ExternalConversationId);
        Assert.Equal(2, conversation.Messages.Count);
    }
}

using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Inbox;
using EbayManager.Api.Integrations.Ebay;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

/// <summary>
/// Minsu 2026-09-29: hội thoại chỉ hiện "Listing 800674885673", không biết khách hỏi sản phẩm nào nên khó tư vấn.
/// Sản phẩm phải theo ItemId của hội thoại; không được lấy sản phẩm của đơn khác làm "sản phẩm đang hỏi".
/// </summary>
public class InboxItemContextTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public InboxItemContextTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    private async Task<Guid> SyncOneAsync(Guid accountId, string buyer, string itemId)
    {
        var suffix = Guid.NewGuid().ToString("N");
        var externalId = $"conv-item-{suffix}";
        _factory.FakeSell.AddMessage(new RemoteMessage
        {
            ConversationId = externalId, MessageId = $"m-{suffix}", SenderUsername = buyer, RecipientUsername = "sandbox_seller",
            BuyerUsername = string.Empty, ItemId = itemId, Body = "How much are the import fees?", SentAt = DateTimeOffset.UtcNow.AddMinutes(-3)
        });
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var account = await db.EbayAccounts.SingleAsync(a => a.Id == accountId);
        await scope.ServiceProvider.GetRequiredService<InboxService>().SyncAccountAsync(account, CancellationToken.None);
        return (await db.Conversations.SingleAsync(c => c.EbayAccountId == accountId && c.ExternalConversationId == externalId)).Id;
    }

    [Fact]
    public async Task Buyer_without_orders_gets_the_listing_title_from_ebay_and_it_is_cached()
    {
        var (client, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var itemId = $"8{Random.Shared.NextInt64(10_000_000_000, 99_999_999_999)}";
        _factory.FakeSell.ItemSummaries[itemId] = new RemoteItemSummary("Mainstays 6-Cube Storage Organizer Bookcase", "https://img.example/bookcase.jpg");
        var id = await SyncOneAsync(accountId, $"asker-{Guid.NewGuid():N}"[..14], itemId);

        var detail = await client.GetFromJsonAsync<JsonElement>($"/api/inbox/{id}");
        Assert.Equal("Mainstays 6-Cube Storage Organizer Bookcase", detail.GetProperty("itemTitle").GetString());
        Assert.Equal("https://img.example/bookcase.jpg", detail.GetProperty("itemImageUrl").GetString());
        Assert.False(detail.GetProperty("orderMatchesItem").GetBoolean());
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("orderId").ValueKind);

        // Lần mở sau và danh sách dùng cache, không gọi Browse thêm.
        var calls = _factory.FakeSell.ItemSummaryCalls;
        await client.GetFromJsonAsync<JsonElement>($"/api/inbox/{id}");
        var list = await client.GetFromJsonAsync<JsonElement>("/api/inbox");
        Assert.Equal(calls, _factory.FakeSell.ItemSummaryCalls);
        var row = list.EnumerateArray().Single(c => c.GetProperty("id").GetGuid() == id);
        Assert.Equal("Mainstays 6-Cube Storage Organizer Bookcase", row.GetProperty("itemTitle").GetString());
    }

    [Fact]
    public async Task Title_comes_from_another_order_of_the_same_listing_and_never_from_an_unrelated_order_of_the_buyer()
    {
        var (client, teamId, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var buyer = $"buyer-{Guid.NewGuid():N}"[..14];
        var otherBuyer = $"other-{Guid.NewGuid():N}"[..14];
        var soldItem = $"7{Random.Shared.NextInt64(10_000_000_000, 99_999_999_999)}";
        var unrelatedItem = $"6{Random.Shared.NextInt64(10_000_000_000, 99_999_999_999)}";
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.EbayOrders.AddRange(
                NewOrder(teamId, accountId, otherBuyer, soldItem, "Front Brake Rotors Pair for Ford F-150"),
                NewOrder(teamId, accountId, buyer, unrelatedItem, "Radiator for Ram 1500"));
            await db.SaveChangesAsync();
        }

        var id = await SyncOneAsync(accountId, buyer, soldItem);
        var detail = await client.GetFromJsonAsync<JsonElement>($"/api/inbox/{id}");

        Assert.Equal("Front Brake Rotors Pair for Ford F-150", detail.GetProperty("itemTitle").GetString());
        // Người mua có đơn khác → vẫn cho link đơn gần nhất nhưng đánh dấu là không đúng listing.
        Assert.NotEqual(JsonValueKind.Null, detail.GetProperty("orderId").ValueKind);
        Assert.False(detail.GetProperty("orderMatchesItem").GetBoolean());
    }

    [Fact]
    public async Task Unknown_listing_keeps_the_id_without_borrowing_the_title_of_an_unrelated_order()
    {
        var (client, teamId, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var buyer = $"buyer-{Guid.NewGuid():N}"[..14];
        var unrelatedItem = $"5{Random.Shared.NextInt64(10_000_000_000, 99_999_999_999)}";
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.EbayOrders.Add(NewOrder(teamId, accountId, buyer, unrelatedItem, "Radiator for Ram 1500"));
            await db.SaveChangesAsync();
        }

        var id = await SyncOneAsync(accountId, buyer, $"4{Random.Shared.NextInt64(10_000_000_000, 99_999_999_999)}");
        var detail = await client.GetFromJsonAsync<JsonElement>($"/api/inbox/{id}");

        Assert.Equal(JsonValueKind.Null, detail.GetProperty("itemTitle").ValueKind);
        Assert.False(string.IsNullOrEmpty(detail.GetProperty("itemId").GetString()));
    }

    [Fact]
    public async Task Buyers_own_order_line_still_wins_and_matches()
    {
        var (client, teamId, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var buyer = $"buyer-{Guid.NewGuid():N}"[..14];
        var item = $"3{Random.Shared.NextInt64(10_000_000_000, 99_999_999_999)}";
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.EbayOrders.Add(NewOrder(teamId, accountId, buyer, item, "Beautiful 3-Piece Electric Salt Pepper Grinder Set"));
            await db.SaveChangesAsync();
        }

        var id = await SyncOneAsync(accountId, buyer, item);
        var detail = await client.GetFromJsonAsync<JsonElement>($"/api/inbox/{id}");

        Assert.Equal("Beautiful 3-Piece Electric Salt Pepper Grinder Set", detail.GetProperty("itemTitle").GetString());
        Assert.True(detail.GetProperty("orderMatchesItem").GetBoolean());
    }

    [Fact]
    public async Task Sync_stores_the_listing_title_and_image_on_the_conversation()
    {
        var (_, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var itemId = $"2{Random.Shared.NextInt64(10_000_000_000, 99_999_999_999)}";
        _factory.FakeSell.ItemSummaries[itemId] = new RemoteItemSummary("Radiator for Ram 1500 2011-2018 V6 3.0L", "https://img.example/radiator.jpg");

        var id = await SyncOneAsync(accountId, $"asker-{Guid.NewGuid():N}"[..14], itemId);

        using var scope = _factory.Services.CreateScope();
        var stored = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Conversations.AsNoTracking().SingleAsync(c => c.Id == id);
        Assert.Equal("Radiator for Ram 1500 2011-2018 V6 3.0L", stored.ItemTitle);
        Assert.Equal("https://img.example/radiator.jpg", stored.ItemImageUrl);
    }

    [Fact]
    public async Task Sync_fills_the_title_from_a_sold_order_line_without_calling_ebay()
    {
        var (_, teamId, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var itemId = $"1{Random.Shared.NextInt64(10_000_000_000, 99_999_999_999)}";
        using (var seed = _factory.Services.CreateScope())
        {
            var db = seed.ServiceProvider.GetRequiredService<AppDbContext>();
            db.EbayOrders.Add(NewOrder(teamId, accountId, $"other-{Guid.NewGuid():N}"[..14], itemId, "Front CV Axle Shaft Assembly for Chevrolet Impala"));
            await db.SaveChangesAsync();
        }

        var calls = _factory.FakeSell.ItemSummaryCalls;
        var id = await SyncOneAsync(accountId, $"asker-{Guid.NewGuid():N}"[..14], itemId);

        using var scope = _factory.Services.CreateScope();
        var stored = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Conversations.AsNoTracking().SingleAsync(c => c.Id == id);
        Assert.Equal("Front CV Axle Shaft Assembly for Chevrolet Impala", stored.ItemTitle);
        Assert.Equal(calls, _factory.FakeSell.ItemSummaryCalls);
    }

    private static EbayOrder NewOrder(Guid teamId, Guid accountId, string buyer, string itemId, string title)
    {
        var order = new EbayOrder
        {
            Id = Guid.NewGuid(), TeamId = teamId, EbayAccountId = accountId, EbayOrderId = $"{Random.Shared.Next(10, 99)}-{Random.Shared.Next(10000, 99999)}-{Random.Shared.Next(10000, 99999)}",
            BuyerUsername = buyer, Total = 20m, OrderDate = DateTimeOffset.UtcNow.AddDays(-2)
        };
        order.Lines.Add(new EbayOrderLine { Id = Guid.NewGuid(), OrderId = order.Id, LineItemId = Guid.NewGuid().ToString("N"), Title = title, Quantity = 1, Price = 20m, ItemId = itemId });
        return order;
    }
}

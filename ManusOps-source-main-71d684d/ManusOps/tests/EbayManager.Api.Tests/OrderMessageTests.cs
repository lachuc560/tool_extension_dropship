using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Orders;
using EbayManager.Api.Integrations.Ebay;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

/// <summary>OD.9 (Minsu 2026-09-29): "Nhắn người mua" mở bảng nhắn ngay trên Chi tiết đơn thay vì chuyển sang Tin nhắn.</summary>
public class OrderMessageTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public OrderMessageTests(CustomWebAppFactory factory) => _factory = factory;

    [Fact]
    public async Task Conversation_prefers_same_listing_and_reply_goes_to_that_conversation()
    {
        var (client, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var buyer = $"buyer-{Guid.NewGuid():N}"[..14];
        var id = await SeedOrderAsync(client, accountId, buyer, "700111");
        Guid sameListing;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var teamId = (await db.EbayAccounts.FirstAsync(a => a.Id == accountId)).TeamId;
            sameListing = Guid.NewGuid();
            db.Conversations.AddRange(
                new Conversation { Id = sameListing, TeamId = teamId, EbayAccountId = accountId, BuyerUsername = buyer, ItemId = "700111", ExternalConversationId = "ext-same", LastMessageAt = DateTimeOffset.UtcNow.AddDays(-3) },
                new Conversation { Id = Guid.NewGuid(), TeamId = teamId, EbayAccountId = accountId, BuyerUsername = buyer, ItemId = "999999", ExternalConversationId = "ext-other", LastMessageAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
        }

        var found = await client.GetFromJsonAsync<JsonElement>($"/api/orders/{id}/conversation", TestAuth.Json);
        Assert.Equal(sameListing, found.GetProperty("conversationId").GetGuid());

        var sent = await client.PostAsJsonAsync($"/api/orders/{id}/message", new { body = "  Hi, your order ships today.  " });
        sent.EnsureSuccessStatusCode();
        Assert.Equal("ext-same", _factory.FakeSell.LastSendConversationId);
        Assert.Equal("Hi, your order ships today.", _factory.FakeSell.LastSendText);
    }

    [Fact]
    public async Task No_conversation_starts_one_on_the_order_listing_and_empty_body_is_rejected()
    {
        var (client, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var buyer = $"buyer-{Guid.NewGuid():N}"[..14];
        var id = await SeedOrderAsync(client, accountId, buyer, "700222");

        var none = await client.GetFromJsonAsync<JsonElement>($"/api/orders/{id}/conversation", TestAuth.Json);
        Assert.Equal(JsonValueKind.Null, none.GetProperty("conversationId").ValueKind);
        Assert.Equal("700222", none.GetProperty("listingId").GetString());

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/api/orders/{id}/message", new { body = "   " })).StatusCode);

        var sent = await client.PostAsJsonAsync($"/api/orders/{id}/message", new { body = "Hello from Beach Auto Shop" });
        sent.EnsureSuccessStatusCode();
        Assert.Contains(_factory.FakeSell.StartedConversations, c => c.Buyer == buyer && c.ListingId == "700222" && c.Text == "Hello from Beach Auto Shop");
    }

    private async Task<Guid> SeedOrderAsync(HttpClient client, Guid accountId, string buyer, string itemId)
    {
        var orderId = $"msg-{Guid.NewGuid():N}"[..16];
        _factory.FakeSell.AddOrders(new RemoteOrder
        {
            OrderId = orderId, BuyerUsername = buyer, Total = 20m, Currency = "USD", PaymentStatus = "PAID", FulfillmentStatus = "NOT_STARTED",
            CreationDate = DateTimeOffset.UtcNow.AddHours(-3), LastModified = DateTimeOffset.UtcNow,
            Lines = [new RemoteOrderLine { LineItemId = $"{orderId}-1", Title = "x", Quantity = 1, Price = 20m, ItemId = itemId }]
        });
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var account = await db.EbayAccounts.FirstAsync(a => a.Id == accountId);
            await scope.ServiceProvider.GetRequiredService<OrderService>().SyncAccountAsync(account, CancellationToken.None);
        }
        var list = await client.GetFromJsonAsync<JsonElement>("/api/orders");
        return list.EnumerateArray().First(o => o.GetProperty("ebayOrderId").GetString() == orderId).GetProperty("id").GetGuid();
    }
}

using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Orders;
using EbayManager.Api.Integrations.Ebay;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

/// <summary>L16: bấm "Đã kéo đơn" (Unprocessed → SentToSupplier kèm ghi chú) phải ghi ngày kéo, người kéo, ghi chú và trả về qua API.</summary>
public class OrderPullTrackingTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public OrderPullTrackingTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Pulling_an_order_records_when_who_and_note_and_a_later_move_keeps_the_first_pull_time()
    {
        var (client, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        _factory.FakeSell.AddOrders(new RemoteOrder
        {
            OrderId = "pull-1", BuyerUsername = "b", Total = 10m, Currency = "USD", PaymentStatus = "PAID", FulfillmentStatus = "NOT_STARTED",
            CreationDate = DateTimeOffset.UtcNow.AddHours(-2), LastModified = DateTimeOffset.UtcNow,
            Lines = [new RemoteOrderLine { LineItemId = "pull-1-1", Title = "x", Quantity = 1, Price = 10m }]
        });
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var account = await db.EbayAccounts.FirstAsync(a => a.Id == accountId);
            await scope.ServiceProvider.GetRequiredService<OrderService>().SyncAccountAsync(account, CancellationToken.None);
        }
        var list = await client.GetFromJsonAsync<JsonElement>("/api/orders");
        var row = list.EnumerateArray().First(o => o.GetProperty("ebayOrderId").GetString() == "pull-1");
        var id = row.GetProperty("id").GetGuid();
        Assert.Equal(JsonValueKind.Null, row.GetProperty("pulledAt").ValueKind);

        var before = DateTimeOffset.UtcNow;
        var pulled = await client.PutAsJsonAsync($"/api/orders/{id}/pipeline", new { status = "SentToSupplier", note = "  NCC #A123, gói kín, không kèm hoá đơn  " });
        pulled.EnsureSuccessStatusCode();
        var dto = await pulled.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json);
        Assert.Equal("SentToSupplier", dto.GetProperty("pipelineStatus").GetString());
        Assert.True(dto.GetProperty("pulledAt").GetDateTimeOffset() >= before.AddSeconds(-1));
        Assert.False(string.IsNullOrWhiteSpace(dto.GetProperty("pulledByName").GetString()));
        Assert.Equal("NCC #A123, gói kín, không kèm hoá đơn", dto.GetProperty("fulfillmentNote").GetString());
        var firstPull = dto.GetProperty("pulledAt").GetDateTimeOffset();

        // Chuyển tiếp sang Đã gửi, không ghi chú: giữ mốc kéo đầu tiên và ghi chú cũ.
        var shipped = await client.PutAsJsonAsync($"/api/orders/{id}/pipeline", new { status = "Shipped" });
        shipped.EnsureSuccessStatusCode();
        var dto2 = await shipped.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json);
        Assert.Equal(firstPull, dto2.GetProperty("pulledAt").GetDateTimeOffset());
        Assert.Equal("NCC #A123, gói kín, không kèm hoá đơn", dto2.GetProperty("fulfillmentNote").GetString());

        using var verify = _factory.Services.CreateScope();
        var order = await verify.ServiceProvider.GetRequiredService<AppDbContext>().EbayOrders.AsNoTracking().SingleAsync(o => o.Id == id);
        Assert.Equal(OrderPipelineStatus.Shipped, order.PipelineStatus);
        Assert.NotNull(order.PulledByUserId);
    }
}

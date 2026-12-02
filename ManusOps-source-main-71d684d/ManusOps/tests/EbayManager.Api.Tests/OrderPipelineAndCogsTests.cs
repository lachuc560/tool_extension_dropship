using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Finance;
using EbayManager.Api.Features.Orders;
using EbayManager.Api.Integrations.Ebay;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

public class OrderPipelineAndCogsTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;
    private static readonly JsonSerializerOptions Json = TestAuth.Json;

    public OrderPipelineAndCogsTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Sync_captures_sla_finance_and_resync_keeps_pipeline()
    {
        var (client, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var orderId = $"pipe-{Guid.NewGuid():N}";
        var shipBy = DateTimeOffset.UtcNow.AddDays(2);
        var deliverBy = DateTimeOffset.UtcNow.AddDays(9);
        _factory.FakeSell.AddOrders(new RemoteOrder
        {
            OrderId = orderId,
            BuyerUsername = "sla_buyer",
            Total = 42.50m,
            Currency = "USD",
            PaymentStatus = "PAID",
            FulfillmentStatus = "NOT_STARTED",
            CreationDate = DateTimeOffset.UtcNow.AddHours(-1),
            LastModified = DateTimeOffset.UtcNow.AddMinutes(-30),
            ShipByDate = shipBy,
            DeliverByDate = deliverBy,
            ItemSubtotal = 35.00m,
            ShippingPaidByBuyer = 5.00m,
            TaxCollected = 2.50m,
            PaymentHoldReason = "New_Seller_Ext_graduation",
            Lines = [new RemoteOrderLine { LineItemId = $"{orderId}-1", Title = "Tee", Quantity = 1, Price = 35.00m, Sku = "SKU1" }]
        });

        await SyncAsync(accountId);

        var list = await client.GetFromJsonAsync<JsonElement>("/api/orders");
        var row = list.EnumerateArray().First(o => o.GetProperty("ebayOrderId").GetString() == orderId);
        var id = row.GetProperty("id").GetGuid();
        Assert.Equal("Unprocessed", row.GetProperty("pipelineStatus").GetString());
        Assert.Equal(shipBy, row.GetProperty("shipByDate").GetDateTimeOffset());
        Assert.Equal(deliverBy, row.GetProperty("deliverByDate").GetDateTimeOffset());
        Assert.Equal("New_Seller_Ext_graduation", row.GetProperty("paymentHoldReason").GetString());
        var finance = row.GetProperty("finance");
        Assert.Equal(35.00m, finance.GetProperty("itemSubtotal").GetDecimal());
        Assert.Equal(5.00m, finance.GetProperty("shippingPaidByBuyer").GetDecimal());
        // Tổng đơn 42.50 gồm 2.50 thuế eBay thu hộ — "thực nhận" của người bán là 40.00
        Assert.Equal(40.00m, finance.GetProperty("totalReceived").GetDecimal());
        Assert.Equal("None", finance.GetProperty("marketplaceFeeSource").GetString());
        Assert.True(finance.GetProperty("marketplaceFee").ValueKind == JsonValueKind.Null);

        // Đổi pipeline nội bộ rồi re-sync — trạng thái nội bộ không bị ghi đè
        var updated = await client.PutAsJsonAsync($"/api/orders/{id}/pipeline", new { status = "SentToSupplier", note = "gửi tay cho NCC" });
        updated.EnsureSuccessStatusCode();
        Assert.Equal("SentToSupplier", (await updated.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("pipelineStatus").GetString());

        _factory.FakeSell.AddOrders(new RemoteOrder
        {
            OrderId = orderId,
            BuyerUsername = "sla_buyer",
            Total = 42.50m,
            PaymentStatus = "PAID",
            FulfillmentStatus = "IN_PROGRESS",
            CreationDate = DateTimeOffset.UtcNow.AddHours(-1),
            LastModified = DateTimeOffset.UtcNow,
            ShipByDate = shipBy,
            DeliverByDate = deliverBy,
            ItemSubtotal = 35.00m
        });
        await SyncAsync(accountId);

        var detail = await client.GetFromJsonAsync<JsonElement>($"/api/orders/{id}");
        Assert.Equal("SentToSupplier", detail.GetProperty("pipelineStatus").GetString());
        Assert.Equal("IN_PROGRESS", detail.GetProperty("fulfillmentStatus").GetString());

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.True(await db.AuditLogs.AnyAsync(a => a.Action == "order.pipeline" && a.EntityId == id.ToString()));
        Assert.Equal(1, await db.OrderFinances.CountAsync(f => f.OrderId == id));

        // Timeline trả về thao tác kèm tên người làm
        var timeline = await client.GetFromJsonAsync<JsonElement>($"/api/orders/{id}/timeline");
        var entry = timeline.EnumerateArray().First(e => e.GetProperty("action").GetString() == "order.pipeline");
        Assert.False(string.IsNullOrWhiteSpace(entry.GetProperty("actorName").GetString()));
        Assert.Contains("SentToSupplier", entry.GetProperty("metadataJson").GetString());

        var invalid = await client.PutAsJsonAsync($"/api/orders/{id}/pipeline", new { status = "KhongTonTai" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [Fact]
    public async Task Assign_order_validates_team_membership()
    {
        var (client, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var orderId = $"asg-{Guid.NewGuid():N}";
        _factory.FakeSell.AddOrders(new RemoteOrder
        {
            OrderId = orderId,
            Total = 10m,
            PaymentStatus = "PAID",
            FulfillmentStatus = "NOT_STARTED",
            CreationDate = DateTimeOffset.UtcNow.AddMinutes(-10),
            LastModified = DateTimeOffset.UtcNow.AddMinutes(-5)
        });
        await SyncAsync(accountId);

        var list = await client.GetFromJsonAsync<JsonElement>("/api/orders");
        var id = list.EnumerateArray().First(o => o.GetProperty("ebayOrderId").GetString() == orderId).GetProperty("id").GetGuid();

        var admin = await client.GetFromJsonAsync<JsonElement>("/api/auth/me");
        var adminId = admin.GetProperty("id").GetGuid();

        var assigned = await client.PutAsJsonAsync($"/api/orders/{id}/assignee", new { assigneeUserId = adminId });
        assigned.EnsureSuccessStatusCode();
        var body = await assigned.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Equal(adminId, body.GetProperty("assigneeUserId").GetGuid());
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("assigneeName").GetString()));

        var unknown = await client.PutAsJsonAsync($"/api/orders/{id}/assignee", new { assigneeUserId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);

        var cleared = await client.PutAsJsonAsync($"/api/orders/{id}/assignee", new { assigneeUserId = (Guid?)null });
        cleared.EnsureSuccessStatusCode();
        Assert.Equal(JsonValueKind.Null, (await cleared.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("assigneeUserId").ValueKind);
    }

    [Fact]
    public async Task Cogs_entries_are_effective_dated_and_update_current_price()
    {
        var (client, _, productId, _) = await TestAuth.SeedListingContextAsync(_factory);

        var first = await client.PostAsJsonAsync($"/api/products/{productId}/cogs", new
        {
            costPrice = 5.00m,
            effectiveFrom = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
            note = "giá NCC đầu năm"
        });
        first.EnsureSuccessStatusCode();
        var second = await client.PostAsJsonAsync($"/api/products/{productId}/cogs", new
        {
            costPrice = 8.00m,
            effectiveFrom = new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero)
        });
        second.EnsureSuccessStatusCode();

        var listed = await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}/cogs");
        Assert.Equal(2, listed.GetArrayLength());

        // Resolve theo ngày đặt đơn: trước 1/6 dùng 5, từ 1/6 dùng 8, trước mọi entry → null
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var entries = await db.CogsEntries.Where(e => e.ProductId == productId).ToListAsync();
            Assert.Equal(5.00m, CogsService.ResolveEffective(entries, new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero)));
            Assert.Equal(8.00m, CogsService.ResolveEffective(entries, new DateTimeOffset(2026, 7, 1, 0, 0, 0, TimeSpan.Zero)));
            Assert.Null(CogsService.ResolveEffective(entries, new DateTimeOffset(2025, 12, 1, 0, 0, 0, TimeSpan.Zero)));

            var product = await db.Products.AsNoTracking().FirstAsync(p => p.Id == productId);
            Assert.Equal(8.00m, product.CostPrice);
        }

        var invalid = await client.PostAsJsonAsync($"/api/products/{productId}/cogs", new { costPrice = 0m });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    private async Task SyncAsync(Guid accountId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var account = await db.EbayAccounts.FirstAsync(a => a.Id == accountId);
        var orders = scope.ServiceProvider.GetRequiredService<OrderService>();
        await orders.SyncAccountAsync(account, CancellationToken.None);
    }
}

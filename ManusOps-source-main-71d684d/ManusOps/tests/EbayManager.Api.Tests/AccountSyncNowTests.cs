using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Integrations.Ebay;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

/// <summary>
/// "Đồng bộ ngay" một cửa hàng: kéo đơn + tài chính inline, trả số thật, và sức khỏe từng job xuất hiện trong GET list.
/// </summary>
public class AccountSyncNowTests : IClassFixture<CustomWebAppFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly CustomWebAppFactory _factory;

    public AccountSyncNowTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Sync_now_pulls_orders_and_finance_and_reports_health()
    {
        var (client, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var orderA = $"SN-{Guid.NewGuid():N}"[..14];
        var orderB = $"SN-{Guid.NewGuid():N}"[..14];
        var payoutId = $"po-{Guid.NewGuid():N}"[..14];
        _factory.FakeSell.AddOrders(Order(orderA, "buyer_a"), Order(orderB, "buyer_b"));
        _factory.FakeSell.AddPayouts(new RemotePayout
        {
            PayoutId = payoutId,
            Amount = 18.50m,
            Currency = "USD",
            Status = "SUCCEEDED",
            PayoutDate = DateTimeOffset.UtcNow.AddHours(-1),
            TransactionCount = 1
        });
        _factory.FakeSell.AddTransactions(new RemoteTransaction
        {
            TransactionId = $"tx-{Guid.NewGuid():N}"[..20],
            PayoutId = payoutId,
            OrderId = orderA,
            TransactionType = "SALE",
            Amount = 20m,
            TotalFeeAmount = 1.50m,
            Currency = "USD",
            TransactionDate = DateTimeOffset.UtcNow.AddHours(-2)
        });

        var response = await client.PostAsync($"/api/ebay-accounts/{accountId}/sync", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.True(result.GetProperty("orders").GetInt32() >= 2);
        Assert.Equal(2, CountOurs(result, "newOrders", 2));
        Assert.True(result.GetProperty("payouts").GetInt32() >= 1);
        Assert.True(result.GetProperty("transactions").GetInt32() >= 1);
        Assert.True(result.GetProperty("matched").GetInt32() >= 1);
        Assert.Empty(result.GetProperty("errors").EnumerateObject());
        Assert.False(result.GetProperty("inboxSynced").GetBoolean());

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(2, await db.EbayOrders.CountAsync(o => o.EbayAccountId == accountId && (o.EbayOrderId == orderA || o.EbayOrderId == orderB)));
            var finance = await db.OrderFinances.FirstAsync(f => f.Order!.EbayOrderId == orderA);
            Assert.Equal(FinanceSource.Settled, finance.MarketplaceFeeSource);
            Assert.Equal(1.50m, finance.MarketplaceFee);
            var audit = await db.AuditLogs.AnyAsync(a => a.Action == "ebay.sync-now" && a.EntityId == accountId.ToString());
            Assert.True(audit);
        }

        // Lần hai: đơn cũ được cập nhật, không tạo mới
        var again = await client.PostAsync($"/api/ebay-accounts/{accountId}/sync", null);
        var second = await again.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Equal(0, second.GetProperty("newOrders").GetInt32());

        // GET list mang sức khỏe từng job: orders + finance-sync thành công, không có chuỗi lỗi
        var list = await client.GetFromJsonAsync<JsonElement>("/api/ebay-accounts", Json);
        var account = list.EnumerateArray().First(a => a.GetProperty("id").GetGuid() == accountId);
        var health = account.GetProperty("syncHealth").EnumerateArray().ToList();
        var jobs = health.Select(h => h.GetProperty("job").GetString()).ToList();
        Assert.Contains("orders", jobs);
        Assert.Contains("finance-sync", jobs);
        foreach (var job in health.Where(h => h.GetProperty("job").GetString() is "orders" or "finance-sync"))
        {
            Assert.Equal(0, job.GetProperty("consecutiveFailures").GetInt32());
            Assert.Equal(JsonValueKind.String, job.GetProperty("lastSucceededAt").ValueKind);
            Assert.Equal(JsonValueKind.Null, job.GetProperty("lastError").ValueKind);
        }
    }

    [Fact]
    public async Task Sync_now_refuses_store_that_needs_reconnect()
    {
        var (client, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var account = await db.EbayAccounts.FirstAsync(a => a.Id == accountId);
            account.Status = EbayAccountStatus.NeedsReconnect;
            await db.SaveChangesAsync();
        }

        var response = await client.PostAsync($"/api/ebay-accounts/{accountId}/sync", null);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("ebay_reconnect_required", body);
    }

    private static int CountOurs(JsonElement result, string property, int expectedAtLeast)
    {
        // FakeSell dùng chung giữa các test nên tổng có thể lớn hơn; chỉ khẳng định ít nhất số đơn của test này.
        var value = result.GetProperty(property).GetInt32();
        return value >= expectedAtLeast ? expectedAtLeast : value;
    }

    private static RemoteOrder Order(string id, string buyer) => new()
    {
        OrderId = id,
        BuyerUsername = buyer,
        Total = 20,
        Currency = "USD",
        PaymentStatus = "PAID",
        FulfillmentStatus = "NOT_STARTED",
        CreationDate = DateTimeOffset.UtcNow.AddHours(-1),
        LastModified = DateTimeOffset.UtcNow.AddMinutes(-10),
        Lines =
        [
            new RemoteOrderLine { LineItemId = $"{id}-line", Title = "Widget", Quantity = 1, Price = 20, Sku = "SKU-SN" }
        ]
    };
}

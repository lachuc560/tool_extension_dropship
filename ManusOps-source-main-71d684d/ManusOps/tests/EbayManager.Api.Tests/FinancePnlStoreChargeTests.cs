using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Features.Finance;
using EbayManager.Api.Features.Orders;
using EbayManager.Api.Integrations.Ebay;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

public class FinancePnlStoreChargeTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public FinancePnlStoreChargeTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Pnl_store_charge_reduces_shop_and_channel_totals_but_not_assignee()
    {
        var (client, _, productId, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        _factory.FakeSell.ClearOrdersAndFinance();
        var product = await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}");
        var sku = product.GetProperty("sku").GetString()!;

        var orderId = $"pnl-store-{Guid.NewGuid():N}";
        _factory.FakeSell.AddOrders(new RemoteOrder
        {
            OrderId = orderId,
            Total = 100m,
            Currency = "USD",
            PaymentStatus = "PAID",
            FulfillmentStatus = "NOT_STARTED",
            CreationDate = DateTimeOffset.UtcNow.AddDays(-2),
            LastModified = DateTimeOffset.UtcNow.AddDays(-1),
            ItemSubtotal = 100m,
            ShippingPaidByBuyer = 0m,
            TaxCollected = 0m,
            Discount = 0m,
            Lines = [new RemoteOrderLine { LineItemId = $"{orderId}-1", Title = "Store fee fixture", Quantity = 1, Price = 100m, Sku = sku }]
        });
        await SyncOrdersAsync(accountId);

        _factory.FakeSell.AddTransactions(
            new RemoteTransaction
            {
                TransactionId = $"tx-{Guid.NewGuid():N}"[..20],
                OrderId = orderId,
                TransactionType = "SALE",
                // eBay trả amount đã trừ 15 phí; lợi nhuận đơn trước phí cửa hàng là 85.
                Amount = 85m,
                TotalFeeAmount = 15m,
                Currency = "USD",
                TransactionDate = DateTimeOffset.UtcNow.AddHours(-6)
            },
            new RemoteTransaction
            {
                TransactionId = $"tx-{Guid.NewGuid():N}"[..20],
                TransactionType = "NON_SALE_CHARGE",
                Amount = -2m,
                Currency = "USD",
                TransactionDate = DateTimeOffset.UtcNow.AddHours(-5)
            });
        await SyncFinanceAsync(accountId);

        var shopReport = await client.GetFromJsonAsync<JsonElement>($"/api/finance/pnl?days=7&groupBy=shop&shopId={accountId}");
        var shopRow = shopReport.GetProperty("rows").EnumerateArray().Single();
        Assert.Equal(-2m, shopRow.GetProperty("storeCharges").GetDecimal());
        Assert.Equal(83m, shopRow.GetProperty("netProfit").GetDecimal());
        var shopAll = shopReport.GetProperty("totals");
        Assert.Equal(-2m, shopAll.GetProperty("storeCharges").GetDecimal());
        Assert.Equal(83m, shopAll.GetProperty("netProfit").GetDecimal());

        var channelReport = await client.GetFromJsonAsync<JsonElement>($"/api/finance/pnl?days=7&groupBy=channel&shopId={accountId}");
        var channelRows = channelReport.GetProperty("rows").EnumerateArray().ToList();
        var channelOrderRow = channelRows.Single(row => row.GetProperty("key").GetString() != "store-charges");
        Assert.Equal(85m, channelOrderRow.GetProperty("netProfit").GetDecimal());
        Assert.Equal(0m, channelOrderRow.GetProperty("storeCharges").GetDecimal());

        var channelChargeRow = channelRows.Single(row => row.GetProperty("key").GetString() == "store-charges");
        Assert.Equal("Chi phí cửa hàng", channelChargeRow.GetProperty("label").GetString());
        Assert.Equal(0, channelChargeRow.GetProperty("orders").GetInt32());
        Assert.Equal(0m, channelChargeRow.GetProperty("revenue").GetDecimal());
        Assert.Equal(0m, channelChargeRow.GetProperty("settledFees").GetDecimal());
        Assert.Equal(0m, channelChargeRow.GetProperty("cogs").GetDecimal());
        Assert.Equal(0m, channelChargeRow.GetProperty("shippingCost").GetDecimal());
        Assert.Equal(-2m, channelChargeRow.GetProperty("storeCharges").GetDecimal());
        Assert.Equal(-2m, channelChargeRow.GetProperty("netProfit").GetDecimal());
        Assert.Equal(JsonValueKind.Null, channelChargeRow.GetProperty("marginPct").ValueKind);

        // `totals` là nguồn duy nhất cho thẻ đầu trang và dòng “Tất cả” trên UI.
        var channelAll = channelReport.GetProperty("totals");
        Assert.Equal(-2m, channelAll.GetProperty("storeCharges").GetDecimal());
        Assert.Equal(shopAll.GetProperty("netProfit").GetDecimal(), channelAll.GetProperty("netProfit").GetDecimal());

        var assigneeReport = await client.GetFromJsonAsync<JsonElement>($"/api/finance/pnl?days=7&groupBy=assignee&shopId={accountId}");
        var assigneeRow = assigneeReport.GetProperty("rows").EnumerateArray().Single();
        Assert.Equal(0m, assigneeRow.GetProperty("storeCharges").GetDecimal());
        Assert.Equal(85m, assigneeRow.GetProperty("netProfit").GetDecimal());
        var assigneeAll = assigneeReport.GetProperty("totals");
        Assert.Equal(0m, assigneeAll.GetProperty("storeCharges").GetDecimal());
        Assert.Equal(85m, assigneeAll.GetProperty("netProfit").GetDecimal());
    }

    private async Task SyncOrdersAsync(Guid accountId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var account = await db.EbayAccounts.FirstAsync(a => a.Id == accountId);
        await scope.ServiceProvider.GetRequiredService<OrderService>().SyncAccountAsync(account, CancellationToken.None);
    }

    private async Task<FinanceSyncResult> SyncFinanceAsync(Guid accountId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var account = await db.EbayAccounts.FirstAsync(a => a.Id == accountId);
        return await scope.ServiceProvider.GetRequiredService<FinanceSyncService>().SyncAccountAsync(account, CancellationToken.None);
    }
}

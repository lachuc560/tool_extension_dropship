using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Finance;
using EbayManager.Api.Features.Orders;
using EbayManager.Api.Integrations.Ebay;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EbayManager.Api.Tests;

/// <summary>
/// Minsu 2026-09-29: cột Phí quảng cáo luôn "Chưa rõ". eBay thu phí Promoted Listings General thành giao dịch NON_SALE_CHARGE riêng,
/// mã đơn nằm trong references[ORDER_ID] → trước đây bị xếp thành chi phí cửa hàng, đơn quảng cáo không bao giờ có phí.
/// </summary>
public class OrderAdFeeTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public OrderAdFeeTests(CustomWebAppFactory factory) => _factory = factory;

    [Fact]
    public async Task Finances_fixture_reads_ad_charge_order_reference_but_not_for_other_charges()
    {
        const string fixture = """
            {"transactions":[
              {"transactionId":"s1","orderId":"20-1","transactionType":"SALE","bookingEntry":"CREDIT","amount":{"value":"27.10","currency":"USD"},"totalFeeAmount":{"value":"5.88","currency":"USD"},
               "orderLineItems":[{"marketplaceFees":[{"feeType":"FINAL_VALUE_FEE","amount":{"value":"5.58","currency":"USD"}},{"feeType":"FINAL_VALUE_FEE_FIXED_PER_ORDER","amount":{"value":"0.30","currency":"USD"}}]}]},
              {"transactionId":"a1","transactionType":"NON_SALE_CHARGE","feeType":"AD_FEE","bookingEntry":"DEBIT","amount":{"value":"1.25","currency":"USD"},"transactionMemo":"Promoted Listings - General fee",
               "references":[{"referenceId":"20-1","referenceType":"ORDER_ID"},{"referenceId":"1234","referenceType":"ITEM_ID"}]},
              {"transactionId":"a2","transactionType":"NON_SALE_CHARGE","feeType":"AD_FEE","bookingEntry":"CREDIT","amount":{"value":"1.25","currency":"USD"},
               "references":[{"referenceId":"20-1","referenceType":"ORDER_ID"}]},
              {"transactionId":"o1","transactionType":"NON_SALE_CHARGE","feeType":"OTHER_FEES","bookingEntry":"DEBIT","amount":{"value":"0.40","currency":"USD"},
               "references":[{"referenceId":"20-1","referenceType":"ORDER_ID"}]},
              {"transactionId":"m1","transactionType":"NON_SALE_CHARGE","bookingEntry":"DEBIT","amount":{"value":"4.95","currency":"USD"},"transactionMemo":"2026-08-31 - 2026-09-29"}
            ]}
            """;
        var client = new EbaySellClient(new HttpClient(new JsonHandler(fixture)),
            Options.Create(new EbayAuthOptions { Environment = "Sandbox" }), NullLogger<EbaySellClient>.Instance);

        var rows = (await client.GetTransactionsAsync("fixture-token", DateTimeOffset.Parse("2026-09-01T00:00:00Z"), null, 200, default)).Transactions;

        var sale = rows.Single(t => t.TransactionId == "s1");
        Assert.Equal(0m, sale.AdFeeAmount);
        var ad = rows.Single(t => t.TransactionId == "a1");
        Assert.Equal("20-1", ad.OrderId);
        Assert.Equal(-1.25m, ad.Amount);
        Assert.Equal(1.25m, ad.AdFeeAmount);
        var credit = rows.Single(t => t.TransactionId == "a2");
        Assert.Equal("20-1", credit.OrderId);
        Assert.Equal(-1.25m, credit.AdFeeAmount);
        // Khoản riêng không phải quảng cáo giữ nguyên cách cũ: không ghép vào đơn (vẫn là chi phí cửa hàng trong báo cáo).
        var other = rows.Single(t => t.TransactionId == "o1");
        Assert.Null(other.OrderId);
        Assert.Null(other.AdFeeAmount);
        var monthly = rows.Single(t => t.TransactionId == "m1");
        Assert.Null(monthly.OrderId);
        Assert.Null(monthly.AdFeeAmount);
    }

    [Fact]
    public async Task Ad_charge_is_matched_to_order_and_reduces_net_while_pnl_total_stays_the_same()
    {
        var (client, _, productId, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        _factory.FakeSell.ClearOrdersAndFinance();
        var product = await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}");
        var sku = product.GetProperty("sku").GetString()!;

        var orderId = $"ad-{Guid.NewGuid():N}"[..16];
        _factory.FakeSell.AddOrders(new RemoteOrder
        {
            OrderId = orderId, Total = 32.98m, Currency = "USD", PaymentStatus = "PAID", FulfillmentStatus = "NOT_STARTED",
            CreationDate = DateTimeOffset.UtcNow.AddDays(-2), LastModified = DateTimeOffset.UtcNow.AddDays(-1),
            ItemSubtotal = 32.98m, ShippingPaidByBuyer = 0m, TaxCollected = 0m, Discount = 0m,
            Lines = [new RemoteOrderLine { LineItemId = $"{orderId}-1", Title = "Ad order", Quantity = 1, Price = 32.98m, Sku = sku, SoldViaAdCampaign = true }]
        });
        await SyncOrdersAsync(accountId);

        _factory.FakeSell.AddTransactions(
            new RemoteTransaction
            {
                TransactionId = $"tx-{Guid.NewGuid():N}"[..20], OrderId = orderId, TransactionType = "SALE",
                Amount = 27.10m, TotalFeeAmount = 5.88m, AdFeeAmount = 0m, Currency = "USD", TransactionDate = DateTimeOffset.UtcNow.AddHours(-6)
            },
            new RemoteTransaction
            {
                TransactionId = $"tx-{Guid.NewGuid():N}"[..20], OrderId = orderId, TransactionType = "NON_SALE_CHARGE",
                Amount = -1.25m, AdFeeAmount = 1.25m, Currency = "USD", Memo = "Promoted Listings - General fee", TransactionDate = DateTimeOffset.UtcNow.AddHours(-5)
            },
            // Phí quảng cáo của đơn app chưa có: vẫn phải vào báo cáo (chi phí cửa hàng), không nằm trong hàng chờ đối chiếu tay.
            new RemoteTransaction
            {
                TransactionId = $"tx-{Guid.NewGuid():N}"[..20], OrderId = "99-00000-00000", TransactionType = "NON_SALE_CHARGE",
                Amount = -0.75m, AdFeeAmount = 0.75m, Currency = "USD", Memo = "Promoted Listings - General fee", TransactionDate = DateTimeOffset.UtcNow.AddHours(-4)
            });
        await SyncFinanceAsync(accountId);

        var list = await client.GetFromJsonAsync<JsonElement>("/api/orders");
        var id = list.EnumerateArray().First(o => o.GetProperty("ebayOrderId").GetString() == orderId).GetProperty("id").GetGuid();
        var detail = await client.GetFromJsonAsync<JsonElement>($"/api/orders/{id}", TestAuth.Json);
        var money = detail.GetProperty("money");
        Assert.Equal(1.25m, money.GetProperty("adFee").GetDecimal());
        Assert.Equal(5.88m, money.GetProperty("sellingFee").GetDecimal());
        Assert.Equal(25.85m, money.GetProperty("net").GetDecimal());
        Assert.Equal(1.25m, detail.GetProperty("settlement").GetProperty("adFee").GetDecimal());
        var listRow = (await client.GetFromJsonAsync<JsonElement>("/api/orders")).EnumerateArray().First(o => o.GetProperty("id").GetGuid() == id);
        Assert.Equal(1.25m, listRow.GetProperty("money").GetProperty("adFee").GetDecimal());

        var pnl = await client.GetFromJsonAsync<JsonElement>($"/api/finance/pnl?days=7&groupBy=shop&shopId={accountId}");
        var totals = pnl.GetProperty("totals");
        Assert.Equal(-0.75m, totals.GetProperty("storeCharges").GetDecimal());
        // 32.98 − 5.88 − 1.25 (quảng cáo, nay trong đơn) − 0.75 (quảng cáo đơn lạ, chi phí cửa hàng) = 25.10: tổng như khi cả hai còn là chi phí cửa hàng.
        Assert.Equal(25.10m, totals.GetProperty("netProfit").GetDecimal());

        var summary = await client.GetFromJsonAsync<JsonElement>($"/api/finance/settlement-summary?days=7&shopId={accountId}");
        Assert.Equal(7.13m, summary.GetProperty("settledFeeTotal").GetDecimal());
        Assert.Equal(0, summary.GetProperty("unmatchedCount").GetInt32());

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var charges = await db.SettlementTransactions.AsNoTracking()
            .Where(t => t.EbayAccountId == accountId && t.TransactionType == "NON_SALE_CHARGE").ToListAsync();
        Assert.Contains(charges, t => t.OrderId == id && t.MatchStatus == TransactionMatchStatus.Matched);
        Assert.Contains(charges, t => t.OrderId == null && t.MatchStatus == TransactionMatchStatus.StoreCharge);
    }

    private async Task SyncOrdersAsync(Guid accountId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var account = await db.EbayAccounts.FirstAsync(a => a.Id == accountId);
        await scope.ServiceProvider.GetRequiredService<OrderService>().SyncAccountAsync(account, CancellationToken.None);
    }

    private async Task SyncFinanceAsync(Guid accountId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var account = await db.EbayAccounts.FirstAsync(a => a.Id == accountId);
        await scope.ServiceProvider.GetRequiredService<FinanceSyncService>().SyncAccountAsync(account, CancellationToken.None);
    }

    private sealed class JsonHandler(string json) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
    }
}

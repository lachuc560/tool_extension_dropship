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

public class OrderMoneyO1Tests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public OrderMoneyO1Tests(CustomWebAppFactory factory) => _factory = factory;

    [Fact]
    public async Task Fulfillment_fixture_reads_ad_variations_holds_sales_reference_and_estimated_fee()
    {
        const string fixture = """
            {"orders":[{
              "orderId":"o1-fixture","creationDate":"2026-09-25T01:36:00Z",
              "salesRecordReference":"1243","totalMarketplaceFee":{"value":"5.89","currency":"USD"},
              "fulfillmentStartInstructions":[{"shippingStep":{"shipTo":{"fullName":"Ed Austin","contactAddress":{"addressLine1":"1 Main St","city":" Aliso Viejo ","stateOrProvince":"CA","postalCode":"92656-1219","countryCode":"US"}}}}],
              "pricingSummary":{"total":{"value":"27.45","currency":"USD"},"priceSubtotal":{"value":"21.99","currency":"USD"},"deliveryCost":{"value":"4.99","currency":"USD"},"priceDiscount":{"value":"1.10","currency":"USD"},"tax":{"value":"1.57","currency":"USD"}},
              "paymentSummary":{"payments":[{"paymentHolds":[
                {"holdReason":"NEW_SELLER","holdAmount":{"value":"2.00","currency":"USD"},"expectedReleaseDate":"2026-10-01T00:00:00Z","holdState":"HELD"},
                {"holdReason":"NEW_SELLER","holdAmount":{"value":"3.25","currency":"USD"},"expectedReleaseDate":"2026-10-03T00:00:00Z","holdState":"HELD"}
              ]}]},
              "lineItems":[
                {"lineItemId":"line-ad","title":"Áo POD","quantity":1,"lineItemCost":{"value":"21.99","currency":"USD"},"properties":{"soldViaAdCampaign":true},"variationAspects":[{"name":"Size","value":"2XL"},{"name":"Color","value":"Black"}]},
                {"lineItemId":"line-organic","title":"Túi","quantity":1,"lineItemCost":{"value":"0","currency":"USD"}}
              ]
            }]}
            """;
        var client = new EbaySellClient(new HttpClient(new JsonHandler(fixture)),
            Options.Create(new EbayAuthOptions { Environment = "Sandbox" }), NullLogger<EbaySellClient>.Instance);

        var page = await client.GetOrdersAsync("fixture-token", DateTimeOffset.Parse("2026-09-01T00:00:00Z"), null, 100, default);
        var order = Assert.Single(page.Orders);
        Assert.Equal("1243", order.SalesRecordReference);
        Assert.Equal("Ed Austin", order.BuyerName);
        Assert.Equal("92656-1219", order.ShipToPostalCode);
        Assert.Equal("Aliso Viejo", order.ShipToCity);
        Assert.Equal("CA", order.ShipToState);
        Assert.Equal(5.89m, order.TotalMarketplaceFee);
        Assert.Equal(5.25m, order.PaymentHoldAmount);
        Assert.Equal(DateTimeOffset.Parse("2026-10-03T00:00:00Z"), order.PaymentHoldExpectedRelease);
        Assert.Equal("HELD", order.PaymentHoldState);
        Assert.True(order.Lines[0].SoldViaAdCampaign);
        Assert.Equal("Size: 2XL · Color: Black", order.Lines[0].VariationSummary);
        Assert.False(order.Lines[1].SoldViaAdCampaign);
        Assert.Null(order.Lines[1].VariationSummary);
    }

    [Fact]
    public void Order_display_math_matches_both_examples_without_changing_report_math()
    {
        var finance = new OrderFinance
        {
            ItemSubtotal = 21.99m, ShippingPaidByBuyer = 4.99m, Discount = 1.10m, TaxCollected = 1.57m,
            MarketplaceFee = 4.64m, MarketplaceFeeSource = FinanceSource.Settled,
            ProductionCost = 0m, ProductionCostSource = ProductionCostSource.Actual
        };
        var normal = FinanceMath.ForOrderDisplay(finance, 27.45m, 0m, 0m);
        Assert.Equal(25.88m, normal.TotalSellerReceives);
        Assert.Equal(27.45m, normal.BuyerPaid);
        Assert.Equal(1.57m, normal.Tax);
        Assert.Equal(4.64m, normal.SellingFee);
        Assert.Equal(21.24m, normal.Net);
        Assert.Equal(21.24m, normal.Profit);
        Assert.Equal(82.1m, normal.Margin);

        finance.MarketplaceFee = 5.89m;
        var advertised = FinanceMath.ForOrderDisplay(finance, 27.45m, 1.25m, 0m);
        Assert.Equal(4.64m, advertised.SellingFee);
        Assert.Equal(1.25m, advertised.AdFee);
        Assert.Equal(19.99m, advertised.Net);
        Assert.Equal(77.2m, advertised.Margin);

        finance.MarketplaceFeeSource = FinanceSource.Estimated;
        Assert.Null(FinanceMath.SettledMarketplaceFee(finance));
        Assert.Equal(25.88m, FinanceMath.NetReceived(finance, 27.45m));
        Assert.Equal(FinanceSource.Estimated, FinanceMath.ForOrderDisplay(finance, 27.45m, null, null).NetSource);
        finance.MarketplaceFee = null;
        finance.MarketplaceFeeSource = FinanceSource.None;
        var missing = FinanceMath.ForOrderDisplay(finance, 27.45m, null, null);
        Assert.Null(missing.Net);
        Assert.Null(missing.Profit);
    }

    [Fact]
    public async Task Ad_state_is_no_after_sync_and_unknown_for_a_legacy_line_not_resynced()
    {
        var (client, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var ebayOrderId = $"o1-organic-{Guid.NewGuid():N}";
        _factory.FakeSell.AddOrders(new RemoteOrder
        {
            OrderId = ebayOrderId, Total = 10m, Currency = "USD", PaymentStatus = "PAID", FulfillmentStatus = "NOT_STARTED",
            CreationDate = DateTimeOffset.UtcNow.AddHours(-1), LastModified = DateTimeOffset.UtcNow.AddMinutes(-10),
            Lines = [new RemoteOrderLine { LineItemId = $"{ebayOrderId}-1", Title = "Túi", Quantity = 1, Price = 10m }]
        });
        await SyncOrdersAsync(accountId);
        Guid orderId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var order = await db.EbayOrders.Include(o => o.Lines).SingleAsync(o => o.EbayOrderId == ebayOrderId);
            orderId = order.Id;
            Assert.False(Assert.Single(order.Lines).SoldViaAdCampaign);
        }
        var organic = await client.GetFromJsonAsync<JsonElement>($"/api/orders/{orderId}");
        Assert.Equal("No", organic.GetProperty("adState").GetString());

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var line = await db.EbayOrderLines.SingleAsync(l => l.OrderId == orderId);
            line.SoldViaAdCampaign = null;
            await db.SaveChangesAsync();
        }
        var legacy = await client.GetFromJsonAsync<JsonElement>($"/api/orders/{orderId}");
        Assert.Equal("Unknown", legacy.GetProperty("adState").GetString());
    }

    [Fact]
    public async Task Order_sync_keeps_settled_fee_after_resync_and_api_returns_money_with_ad_state()
    {
        var (client, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        _factory.FakeSell.ClearOrdersAndFinance();
        var ebayOrderId = $"o1-{Guid.NewGuid():N}";
        var remote = new RemoteOrder
        {
            OrderId = ebayOrderId, Total = 27.45m, Currency = "USD", PaymentStatus = "PAID", FulfillmentStatus = "NOT_STARTED",
            CreationDate = DateTimeOffset.UtcNow.AddHours(-2), LastModified = DateTimeOffset.UtcNow.AddMinutes(-30),
            ItemSubtotal = 21.99m, ShippingPaidByBuyer = 4.99m, Discount = 1.10m, TaxCollected = 1.57m,
            TotalMarketplaceFee = 5.89m, SalesRecordReference = "1243",
            PaymentHoldAmount = 5.25m, PaymentHoldState = "HELD", PaymentHoldExpectedRelease = DateTimeOffset.UtcNow.AddDays(5),
            Lines = [new RemoteOrderLine { LineItemId = $"{ebayOrderId}-1", Title = "Áo POD", Quantity = 1,
                Price = 21.99m, SoldViaAdCampaign = true, VariationSummary = "Size: 2XL" }]
        };
        _factory.FakeSell.AddOrders(remote);
        await SyncOrdersAsync(accountId);

        Guid orderId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var order = await db.EbayOrders.Include(o => o.Finance).Include(o => o.Lines).SingleAsync(o => o.EbayOrderId == ebayOrderId);
            orderId = order.Id;
            Assert.Equal(FinanceSource.Estimated, order.Finance!.MarketplaceFeeSource);
            Assert.Equal(5.89m, order.Finance.MarketplaceFee);
            Assert.True(Assert.Single(order.Lines).SoldViaAdCampaign);
            order.Finance.ProductionCost = 0m;
            order.Finance.ProductionCostSource = ProductionCostSource.Actual;
            await db.SaveChangesAsync();
        }

        var estimated = await client.GetFromJsonAsync<JsonElement>($"/api/orders/{orderId}");
        Assert.Equal("Yes", estimated.GetProperty("adState").GetString());
        Assert.Equal("Estimated", estimated.GetProperty("money").GetProperty("netSource").GetString());
        Assert.Equal(19.99m, estimated.GetProperty("money").GetProperty("net").GetDecimal());
        Assert.Equal("Size: 2XL", estimated.GetProperty("lines")[0].GetProperty("variationSummary").GetString());

        _factory.FakeSell.AddTransactions(new RemoteTransaction
        {
            TransactionId = $"tx-{Guid.NewGuid():N}", OrderId = ebayOrderId, TransactionType = "SALE",
            Amount = 19.99m, TotalFeeAmount = 5.89m, AdFeeAmount = 1.25m,
            Currency = "USD", TransactionDate = DateTimeOffset.UtcNow.AddMinutes(-20)
        });
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var account = await db.EbayAccounts.FirstAsync(a => a.Id == accountId);
            await scope.ServiceProvider.GetRequiredService<FinanceSyncService>().SyncAccountAsync(account, default);
        }
        await SyncOrdersAsync(accountId);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var finance = await db.OrderFinances.SingleAsync(f => f.OrderId == orderId);
            Assert.Equal(FinanceSource.Settled, finance.MarketplaceFeeSource);
            Assert.Equal(5.89m, finance.MarketplaceFee);
        }
        var settled = await client.GetFromJsonAsync<JsonElement>($"/api/orders/{orderId}");
        var money = settled.GetProperty("money");
        Assert.Equal("Settled", money.GetProperty("feeSource").GetString());
        Assert.Equal(4.64m, money.GetProperty("sellingFee").GetDecimal());
        Assert.Equal(1.25m, money.GetProperty("adFee").GetDecimal());
        Assert.Equal(19.99m, money.GetProperty("net").GetDecimal());
        Assert.Equal(77.2m, money.GetProperty("margin").GetDecimal());
    }

    private async Task SyncOrdersAsync(Guid accountId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var account = await db.EbayAccounts.FirstAsync(a => a.Id == accountId);
        await scope.ServiceProvider.GetRequiredService<OrderService>().SyncAccountAsync(account, default);
    }

    private sealed class JsonHandler(string json) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
    }
}

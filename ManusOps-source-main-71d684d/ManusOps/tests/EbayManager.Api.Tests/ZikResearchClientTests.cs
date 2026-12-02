using System.Net;
using System.Text.Json;
using EbayManager.Api.Integrations.Zik;

namespace EbayManager.Api.Tests;

/// <summary>Trending phần 2: ZikClient đọc Category Research, Competitor Research, ngách / seller / sự kiện / bán chạy tuần (mẫu thật chụp 2026-10-11).</summary>
public class ZikResearchClientTests
{
    private readonly FakeTime _time = new();
    private readonly InMemoryZikSessionStore _store = new();

    private ZikClient Client(FakeZikHandler handler)
    {
        _store.Session = new ZikSession(ZikTestKit.Jwt(_time.Now.AddHours(4)), _time.Now.AddHours(4),
            new Dictionary<string, string> { ["refresh_token"] = "r1", ["zik_sid"] = "s1" }, _time.Now.AddHours(-1), false);
        return ZikTestKit.Client(handler, _store, _time);
    }

    [Fact]
    public async Task Category_research_sends_page_body_with_cookie_and_parses_listings()
    {
        var handler = new FakeZikHandler(r => r.Path == "categoryResearch/getCategoryResearch"
            ? ZikTestKit.Json(ZikTestKit.Fixture("category-research.json"))
            : new HttpResponseMessage(HttpStatusCode.NotFound));

        var result = await Client(handler).GetKeywordResearchAsync("insulated tumbler", CancellationToken.None);

        var request = handler.Requests.Single();
        Assert.Equal(HttpMethod.Post, request.Method);
        // ZIK trả 401 khi thiếu cookie phiên dù Bearer đúng — phải gửi cả hai.
        Assert.Contains("zik_sid=s1", request.Cookie);
        Assert.StartsWith("Bearer ", request.Authorization);
        using (var body = JsonDocument.Parse(request.Body!))
        using (var expected = JsonDocument.Parse(ZikTestKit.Fixture("category-research-body.json")))
        {
            foreach (var property in expected.RootElement.EnumerateObject())
            {
                Assert.True(body.RootElement.TryGetProperty(property.Name, out var sent), $"thiếu trường {property.Name}");
                Assert.Equal(property.Value.GetRawText(), sent.GetRawText());
            }
        }

        Assert.Equal(1516, result.TotalSales);
        Assert.Equal(58, result.ListingsWithSales);
        Assert.Equal(115414, result.TotalListings);
        Assert.Equal(23.87m, Math.Round(result.AveragePrice!.Value, 2));
        Assert.Equal(3, result.ListingsReturned);
        var top = result.Listings[0];
        Assert.Equal(("123620860056", 406, 11.95m, "flasks"), (top.ItemId, top.Sales, top.Price!.Value, top.Seller));
        Assert.Equal("849082003338", top.Upc);
        // "Does not apply" không phải mã UPC.
        Assert.Null(result.Listings[2].Upc);
        Assert.False(top.IsAmazonDropship);
    }

    [Fact]
    public async Task Store_search_parses_shop_metrics_and_30_14_7_day_sales()
    {
        var handler = new FakeZikHandler(r => r.Path == "CompetitiorResearch/ebay/store-search"
            ? ZikTestKit.Json(ZikTestKit.Fixture("store-search.json"))
            : new HttpResponseMessage(HttpStatusCode.NotFound));

        var result = await Client(handler).GetSellerResearchAsync("greatstar_official_store", CancellationToken.None);

        using (var body = JsonDocument.Parse(handler.Requests.Single().Body!))
        {
            Assert.Equal("greatstar_official_store", body.RootElement.GetProperty("competitor").GetString());
            Assert.Equal("30,14,7", body.RootElement.GetProperty("dateRange").GetString());
            Assert.True(body.RootElement.GetProperty("getDetails").GetBoolean());
        }

        Assert.Equal(4364, result.ActiveListings);
        Assert.Equal(94.55m, result.SellThroughPercent);
        Assert.Equal(4126, result.QuantitySold);
        Assert.Equal("CN", result.CountryCode);
        Assert.False(result.IsAmazonDropship);
        var first = result.Listings[0];
        Assert.Equal(("385051822388", 17, 43, 115), (first.ItemId, first.Sales7d!.Value, first.Sales14d!.Value, first.Sales30d!.Value));
        Assert.Equal(14.79m, first.Price);
    }

    [Fact]
    public async Task Dashboard_insights_parse_niches_sellers_events_and_weekly_best_sellers()
    {
        var handler = new FakeZikHandler(r => r.Path.Split('?')[0] switch
        {
            "DashboardInsight/TrendingeBayNiches" => ZikTestKit.Json(ZikTestKit.Fixture("niches.json")),
            "DashboardInsight/TrendingeBaySeller" => ZikTestKit.Json(ZikTestKit.Fixture("sellers.json")),
            "DashboardInsight/UpcomingEvent" => ZikTestKit.Json(ZikTestKit.Fixture("events.json")),
            "Dashboard/GetEbayWeeklyBestSellers" => ZikTestKit.Json(ZikTestKit.Fixture("weekly-best-sellers.json")),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound)
        });
        var client = Client(handler);

        var niches = await client.GetTrendingNichesAsync(CancellationToken.None);
        var sellers = await client.GetTrendingSellersAsync(CancellationToken.None);
        var events = await client.GetUpcomingEventsAsync(CancellationToken.None);
        var weekly = await client.GetWeeklyBestSellersAsync(CancellationToken.None);

        Assert.Contains("nichesLocation=US", handler.Requests[0].Path);
        Assert.Equal(5, niches.Count);
        Assert.Equal(new ZikNiche("white poly mailers", 48814, true), niches[0]);
        Assert.Equal(("gruv-entertainment", 671336L), (sellers[0].SellerName, sellers[0].Sales!.Value));
        Assert.Equal("New Year Day", events[0].Name);
        Assert.Equal(new DateOnly(2026, 1, 1), events[0].Date);
        Assert.Contains("Resistance Bands", events[0].Keywords);
        Assert.Equal(("225091559627", 1321), (weekly[0].ItemId, weekly[0].SevenDaySales!.Value));
    }
}

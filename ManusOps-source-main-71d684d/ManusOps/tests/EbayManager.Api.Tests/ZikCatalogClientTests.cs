using System.Net;
using System.Text.Json;
using EbayManager.Api.Integrations.Zik;

namespace EbayManager.Api.Tests;

/// <summary>Trending phần 3: ZikClient đọc Product Explorer, 500 Best Selling 48 giờ, tìm hàng Amazon (mẫu thật chụp 2026-10-11).</summary>
public class ZikCatalogClientTests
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
    public async Task Explorer_sends_the_page_body_with_our_filters_and_parses_7_14_30_day_sales()
    {
        var handler = new FakeZikHandler(r => r.Path == "productExplorer/ebay/search"
            ? ZikTestKit.Json(ZikTestKit.Fixture("explorer.json"))
            : new HttpResponseMessage(HttpStatusCode.NotFound));

        var items = await Client(handler).ExploreProductsAsync(
            new ZikExplorerQuery(null, "Home & Garden", AmazonUsOnly: true, 10m, 150m, 10, ExcludeVero: true, ExcludeRisky: true), 3, CancellationToken.None);

        using (var body = JsonDocument.Parse(handler.Requests.Single().Body!))
        using (var page = JsonDocument.Parse(ZikTestKit.Fixture("explorer-body.json")))
        {
            // Đủ mọi trường trang ZIK gửi; chỉ bộ lọc của mình khác.
            foreach (var property in page.RootElement.EnumerateObject())
            {
                Assert.True(body.RootElement.TryGetProperty(property.Name, out _), $"thiếu trường {property.Name}");
            }

            var root = body.RootElement;
            Assert.Equal(("Home & Garden", "ebay.com", "United States"), (root.GetProperty("categories").GetString(), root.GetProperty("marketplace").GetString(), root.GetProperty("shippingLocation").GetString()));
            Assert.True(root.GetProperty("isAmazonUSDropShipping").GetBoolean());
            Assert.True(root.GetProperty("excludeVero").GetBoolean() && root.GetProperty("excludeRisky").GetBoolean());
            Assert.Equal((10m, 150m, 10, 3, 100), (root.GetProperty("priceMin").GetDecimal(), root.GetProperty("priceMax").GetDecimal(),
                root.GetProperty("salesMin").GetInt32(), root.GetProperty("pageNumber").GetInt32(), root.GetProperty("pageSize").GetInt32()));
            Assert.Equal("thirtyDaysSales", root.GetProperty("orderBy").GetString());
        }

        Assert.Equal(3, items.Count);
        var boxes = items[0];
        Assert.Equal(("224795703075", "theboxery", 17.25m, 151, 251, 594), (boxes.ItemId, boxes.Seller, boxes.Price!.Value, boxes.Sales7d!.Value, boxes.Sales14d!.Value, boxes.Sales30d!.Value));
        Assert.True(boxes.IsAmazonUs);
        Assert.Equal(new DateTimeOffset(2022, 1, 17, 0, 0, 0, TimeSpan.Zero), boxes.UploadedAt);
    }

    [Fact]
    public async Task Best_selling_reads_48_hour_sales_and_dollar_prices()
    {
        var handler = new FakeZikHandler(r => r.Path == "ZikPro/GetBestSellingItems?location=EBAY-US"
            ? ZikTestKit.Json(ZikTestKit.Fixture("best-selling.json"))
            : new HttpResponseMessage(HttpStatusCode.NotFound));

        var items = await Client(handler).GetBestSellingItemsAsync(CancellationToken.None);

        Assert.Equal(HttpMethod.Get, handler.Requests.Single().Method);
        Assert.Equal(3, items.Count);
        Assert.Equal(("157190058664", 24m, 2946, "adidas_official"), (items[0].ItemId, items[0].Price!.Value, items[0].Sales48h!.Value, items[0].Seller));
        Assert.Equal(1015.29m, items[2].Price); // "$1,015.29"
    }

    [Fact]
    public async Task Amazon_match_posts_ebay_id_and_price_and_reads_asin_stock_and_prime()
    {
        var handler = new FakeZikHandler(r => r.Path.StartsWith("ThirdParty/FindItemOnAmazon?ebayId=386898381103&", StringComparison.Ordinal)
            ? ZikTestKit.Json(ZikTestKit.Fixture("amazon-found.json"))
            : r.Path.StartsWith("ThirdParty/FindItemOnAmazon?", StringComparison.Ordinal)
                ? ZikTestKit.Json(ZikTestKit.Fixture("amazon-not-found.json"))
                : new HttpResponseMessage(HttpStatusCode.NotFound));
        var client = Client(handler);

        var found = await client.FindAmazonMatchAsync("386898381103", 13.99m, CancellationToken.None);
        var missing = await client.FindAmazonMatchAsync("157190058664", 24m, CancellationToken.None);

        var request = handler.Requests[0];
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("ThirdParty/FindItemOnAmazon?ebayId=386898381103&originalPrice=13.99&isUK=false&isUS=true", request.Path);
        Assert.NotNull(found);
        Assert.Equal(("B0CCHFCN3V", 5.99m, false, true, 1), (found!.Asin, found.Price!.Value, found.Prime!.Value, found.OutOfStock!.Value, found.Reviews!.Value));
        Assert.Null(missing);
    }

    [Fact]
    public async Task Walmart_match_reads_the_item_fields_the_zik_page_reads_and_treats_odd_shapes_as_not_found()
    {
        // Mẫu dựng theo đúng tên trường trang ZIK đọc (result.item.asin / amazonTitle / amazonFormattedPrice / outOfStock — bundle 2026-10-11).
        var handler = new FakeZikHandler(r => r.Path == "thirdParty/FindItemOnWalmart?ebayId=730000000001"
            ? ZikTestKit.Json(ZikTestKit.Fixture("walmart-found.json"))
            : ZikTestKit.Json("{\"result\":{\"message\":\"not found\"},\"success\":true}"));
        var client = Client(handler);

        var found = await client.FindWalmartMatchAsync("730000000001", CancellationToken.None);
        var missing = await client.FindWalmartMatchAsync("730000000002", CancellationToken.None);

        Assert.Equal(HttpMethod.Post, handler.Requests[0].Method);
        Assert.NotNull(found);
        Assert.Equal(("123456789", "Patio Umbrella Base 40 lb", 14.97m, false), (found!.Asin, found.Title, found.Price!.Value, found.OutOfStock!.Value));
        Assert.Null(missing);
    }
}

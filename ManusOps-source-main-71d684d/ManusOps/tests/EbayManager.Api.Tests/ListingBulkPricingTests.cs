using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

public class ListingBulkPricingTests(CustomWebAppFactory factory) : IClassFixture<CustomWebAppFactory>
{
    private async Task ChangeAsync(Action<AppDbContext> change)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        change(db);
        await db.SaveChangesAsync();
    }

    private static async Task<JsonElement> BulkAsync(HttpClient client, Guid product, params object[] targets)
    {
        var response = await client.PostAsJsonAsync("/api/listings/bulk", new { productIds = new[] { product }, targets, categoryId = "COMMON", marketplaceId = "EBAY_US" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    [Theory]
    [InlineData("Set", 12.995, 13.00)]
    [InlineData("Percent", 30, 13.00)]
    [InlineData("Percent", -10, 9.00)]
    [InlineData("Delta", 2.995, 13.00)]
    [InlineData("Delta", -2, 8.00)]
    [InlineData("Product", 999, 10.00)]
    public async Task Computes_rounds_and_returns_the_price_used(string mode, decimal value, decimal expected)
    {
        var (client, _, product, account) = await TestAuth.SeedListingContextAsync(factory);
        await ChangeAsync(db => db.Products.Single(p => p.Id == product).SalePrice = 10m);
        var result = await BulkAsync(client, product, new { ebayAccountId = account, priceMode = mode, priceValue = value, quantity = 7, categoryId = "SHOP" });
        var item = Assert.Single(result.GetProperty("items").EnumerateArray());
        Assert.Equal("Created", item.GetProperty("outcome").GetString());
        Assert.Equal(expected, item.GetProperty("price").GetDecimal());
        Assert.Equal(7, item.GetProperty("quantity").GetInt32());
        Assert.Equal("USD", item.GetProperty("currency").GetString());
        Assert.Equal("SHOP", item.GetProperty("categoryId").GetString());
        var listing = await client.GetFromJsonAsync<JsonElement>($"/api/listings/{item.GetProperty("listingId").GetGuid()}");
        Assert.Equal(expected, listing.GetProperty("price").GetDecimal());
        Assert.Equal("Draft", listing.GetProperty("status").GetString());
    }

    [Theory]
    [InlineData("Delta", -20)]
    [InlineData("Set", 0)]
    [InlineData("Set", 0.004)]
    [InlineData("Percent", -100)]
    public async Task Non_positive_price_fails_only_its_pair(string mode, decimal value)
    {
        var (client, _, product, account) = await TestAuth.SeedListingContextAsync(factory);
        var (_, _, _, other) = await TestAuth.SeedListingContextAsync(factory);
        var result = await BulkAsync(client, product, new { ebayAccountId = account, priceMode = mode, priceValue = value }, new { ebayAccountId = other, priceMode = "Set", priceValue = 25m });
        Assert.Equal(1, result.GetProperty("created").GetInt32());
        Assert.Equal(1, result.GetProperty("failed").GetInt32());
        Assert.Contains(result.GetProperty("items").EnumerateArray(), item => item.GetProperty("message").GetString() == "Giá sau điều chỉnh phải lớn hơn 0");
    }

    [Theory]
    [InlineData("Set")]
    [InlineData("Percent")]
    [InlineData("Delta")]
    [InlineData("Unknown")]
    public async Task Missing_value_or_unknown_mode_is_a_pair_error(string mode)
    {
        var (client, _, product, account) = await TestAuth.SeedListingContextAsync(factory);
        var result = await BulkAsync(client, product, new { ebayAccountId = account, priceMode = mode });
        Assert.Equal(1, result.GetProperty("failed").GetInt32());
        Assert.Equal("Error", result.GetProperty("items")[0].GetProperty("outcome").GetString());
    }

    [Fact]
    public async Task Old_payload_keeps_price_quantity_and_category_fallbacks_and_duplicate_behavior()
    {
        var (client, team, product, account) = await TestAuth.SeedListingContextAsync(factory);
        var (_, _, _, other) = await TestAuth.SeedListingContextAsync(factory);
        await ChangeAsync(db =>
        {
            var template = new ListingTemplate { Id = Guid.NewGuid(), TeamId = team, Name = "L3", DefaultCategoryId = "TEMPLATE" };
            db.ListingTemplates.Add(template);
            db.Products.Single(p => p.Id == product).ListingTemplateId = template.Id;
        });
        var result = await BulkAsync(client, product, new { ebayAccountId = account });
        var item = result.GetProperty("items")[0];
        Assert.Equal(19.99m, item.GetProperty("price").GetDecimal());
        Assert.Equal(3, item.GetProperty("quantity").GetInt32());
        Assert.Equal("COMMON", item.GetProperty("categoryId").GetString());
        var templateResult = await client.PostAsJsonAsync("/api/listings/bulk", new { productIds = new[] { product }, targets = new[] { new { ebayAccountId = other, categoryId = " " } }, categoryId = " " });
        Assert.Equal("TEMPLATE", (await templateResult.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("items")[0].GetProperty("categoryId").GetString());
        var duplicate = await BulkAsync(client, product, new { ebayAccountId = account, priceMode = "Set", priceValue = 99m });
        Assert.Equal(1, duplicate.GetProperty("skipped").GetInt32());
        var existing = await client.GetFromJsonAsync<JsonElement>($"/api/listings/{item.GetProperty("listingId").GetGuid()}");
        Assert.Equal(19.99m, existing.GetProperty("price").GetDecimal());
    }

    [Fact]
    public async Task Two_shops_keep_distinct_prices_and_zero_quantity_is_draft_but_not_publishable()
    {
        var (client, _, product, account) = await TestAuth.SeedListingContextAsync(factory);
        var (_, _, _, other) = await TestAuth.SeedListingContextAsync(factory);
        var result = await BulkAsync(client, product, new { ebayAccountId = account, priceMode = "Set", priceValue = 15m, quantity = 0 }, new { ebayAccountId = other, priceMode = "Set", priceValue = 22m, quantity = 4 });
        var first = result.GetProperty("items")[0];
        var listingIds = result.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("listingId").GetGuid()).ToArray();
        var listed = (await client.GetFromJsonAsync<JsonElement>("/api/listings")).EnumerateArray().Where(item => listingIds.Contains(item.GetProperty("id").GetGuid())).ToArray();
        Assert.Equal(new[] { 15m, 22m }, listed.Select(item => item.GetProperty("price").GetDecimal()).Order());
        Assert.All(listed, item => Assert.Equal("Draft", item.GetProperty("status").GetString()));
        var check = await client.PostAsJsonAsync("/api/listings/check", new { listingIds = new[] { first.GetProperty("listingId").GetGuid() } });
        var errors = (await check.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("items")[0].GetProperty("errors");
        Assert.Contains("Số lượng phải từ 1", errors.GetProperty("quantity")[0].GetString());
    }

    [Theory]
    [InlineData("Product")]
    [InlineData("Percent")]
    [InlineData("Delta")]
    public async Task Vnd_requires_Set_and_does_not_change_product_or_block_other_shops(string mode)
    {
        var (client, _, product, account) = await TestAuth.SeedListingContextAsync(factory);
        var (_, _, _, other) = await TestAuth.SeedListingContextAsync(factory);
        await ChangeAsync(db => { var p = db.Products.Single(p => p.Id == product); p.Currency = "VND"; p.CostPrice = p.SalePrice = 350000; });
        var result = await BulkAsync(client, product, new { ebayAccountId = account, priceMode = mode, priceValue = 20m }, new { ebayAccountId = other, priceMode = "Set", priceValue = 24.99m });
        Assert.Equal(1, result.GetProperty("created").GetInt32());
        Assert.Equal(1, result.GetProperty("failed").GetInt32());
        Assert.Equal("Giá vốn đang là VND; đặt giá bán USD cho cửa hàng này", result.GetProperty("items")[0].GetProperty("message").GetString());
        Assert.Equal("USD", result.GetProperty("items")[1].GetProperty("currency").GetString());
        Assert.Equal(24.99m, result.GetProperty("items")[1].GetProperty("price").GetDecimal());
        using var scope = factory.Services.CreateScope();
        var saved = scope.ServiceProvider.GetRequiredService<AppDbContext>().Products.Single(p => p.Id == product);
        Assert.Equal("VND", saved.Currency);
        Assert.Equal(350000m, saved.SalePrice);
        Assert.Equal(350000m, saved.CostPrice);
    }

    [Theory]
    [InlineData("EBAY_US", "USD")]
    [InlineData(" ebay_gb ", "GBP")]
    [InlineData("EBAY_CA", "CAD")]
    [InlineData("EBAY_AU", "AUD")]
    [InlineData("EBAY_DE", "EUR")]
    [InlineData("OTHER", "USD")]
    public async Task Marketplace_controls_currency_for_bulk_and_single_even_with_conflicting_request_currency(string marketplace, string currency)
    {
        var (client, _, product, account) = await TestAuth.SeedListingContextAsync(factory);
        var (_, _, _, other) = await TestAuth.SeedListingContextAsync(factory);
        var bulk = await BulkAsync(client, product, new { ebayAccountId = account, marketplaceId = marketplace, priceMode = "Set", priceValue = 21.50m });
        Assert.Equal(currency, bulk.GetProperty("items")[0].GetProperty("currency").GetString());
        var single = await client.PostAsJsonAsync("/api/listings", new { productId = product, ebayAccountId = other, marketplaceId = marketplace, currency = "VND", price = 19m });
        Assert.Equal(HttpStatusCode.OK, single.StatusCode);
        Assert.Equal(currency, (await single.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("currency").GetString());
    }

    [Fact]
    public async Task Single_mismatch_without_price_is_400_with_price_field_and_precheck_is_read_only_yellow()
    {
        var (client, _, product, account) = await TestAuth.SeedListingContextAsync(factory);
        await ChangeAsync(db => db.Products.Single(p => p.Id == product).Currency = "VND");
        var single = await client.PostAsJsonAsync("/api/listings", new { productId = product, ebayAccountId = account, currency = "USD" });
        Assert.Equal(HttpStatusCode.BadRequest, single.StatusCode);
        var body = await single.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains("USD", body.GetProperty("fieldErrors").GetProperty("price")[0].GetString());
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var counts = (db.Listings.Count(), db.AuditLogs.Count());
        var check = await client.PostAsJsonAsync("/api/listings/precheck", new { productIds = new[] { product }, ebayAccountIds = new[] { account } });
        Assert.Equal("CurrencyMismatch", (await check.Content.ReadFromJsonAsync<JsonElement>())[0].GetProperty("outcome").GetString());
        Assert.Equal(counts, (db.Listings.Count(), db.AuditLogs.Count()));
        await TestAuth.CreateDraftAsync(client, product, account);
        var duplicate = await client.PostAsJsonAsync("/api/listings/precheck", new { productIds = new[] { product }, ebayAccountIds = new[] { account } });
        Assert.Equal("Duplicate", (await duplicate.Content.ReadFromJsonAsync<JsonElement>())[0].GetProperty("outcome").GetString());
    }

    [Fact]
    public async Task Legacy_draft_with_wrong_marketplace_currency_is_reported_by_publish_check()
    {
        var (client, _, product, account) = await TestAuth.SeedListingContextAsync(factory);
        var listing = await TestAuth.CreateDraftAsync(client, product, account);
        await ChangeAsync(db => db.Listings.Single(l => l.Id == listing).Currency = "VND");
        var check = await client.PostAsJsonAsync("/api/listings/check", new { listingIds = new[] { listing } });
        var errors = (await check.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("items")[0].GetProperty("errors");
        Assert.Contains("USD", errors.GetProperty("currency")[0].GetString());
    }
    [Theory]
    [InlineData("Set")]
    [InlineData("Percent")]
    public async Task Excessive_price_only_fails_its_pair_instead_of_overflowing_storage_or_arithmetic(string mode)
    {
        var (client, _, product, account) = await TestAuth.SeedListingContextAsync(factory);
        var (_, _, _, other) = await TestAuth.SeedListingContextAsync(factory);
        var result = await BulkAsync(client, product, new { ebayAccountId = account, priceMode = mode, priceValue = decimal.MaxValue }, new { ebayAccountId = other, priceMode = "Set", priceValue = 25m });
        Assert.Equal(1, result.GetProperty("failed").GetInt32());
        Assert.Equal(1, result.GetProperty("created").GetInt32());
    }

    [Fact]
    public async Task Common_marketplace_is_the_fallback_and_precheck_can_check_its_currency()
    {
        var (client, _, product, account) = await TestAuth.SeedListingContextAsync(factory);
        await ChangeAsync(db => db.Products.Single(p => p.Id == product).Currency = " gbp ");
        var check = await client.PostAsJsonAsync("/api/listings/precheck", new { productIds = new[] { product }, ebayAccountIds = new[] { account }, marketplaceId = "EBAY_GB", categoryId = "1234" });
        Assert.Equal("Ok", (await check.Content.ReadFromJsonAsync<JsonElement>())[0].GetProperty("outcome").GetString());
        var result = await client.PostAsJsonAsync("/api/listings/bulk", new { productIds = new[] { product }, targets = new[] { new { ebayAccountId = account, marketplaceId = " ", priceMode = "Percent", priceValue = 100m } }, marketplaceId = "EBAY_GB" });
        var item = (await result.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("items")[0];
        Assert.Equal("GBP", item.GetProperty("currency").GetString());
        Assert.Equal(39.98m, item.GetProperty("price").GetDecimal());
    }

    [Theory]
    [InlineData(10.02, 25, 12.53)]
    [InlineData(10.03, 50, 15.05)]
    public async Task Percentage_rounding_matches_the_decimal_preview(decimal price, decimal percent, decimal expected)
    {
        var (client, _, product, account) = await TestAuth.SeedListingContextAsync(factory);
        await ChangeAsync(db => db.Products.Single(p => p.Id == product).SalePrice = price);
        var result = await BulkAsync(client, product, new { ebayAccountId = account, priceMode = "Percent", priceValue = percent });
        Assert.Equal(expected, result.GetProperty("items")[0].GetProperty("price").GetDecimal());
    }

}

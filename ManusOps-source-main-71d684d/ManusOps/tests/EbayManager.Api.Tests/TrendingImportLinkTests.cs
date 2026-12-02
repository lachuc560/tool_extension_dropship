using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

/// <summary>Trending ZIK phần 1: extension nhập sản phẩm trùng mã nguồn (ASIN…) → dòng trending tự sang "Đã nhập".</summary>
public class TrendingImportLinkTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public TrendingImportLinkTests(CustomWebAppFactory factory) => _factory = factory;

    [Fact]
    public async Task Amazon_import_with_matching_asin_marks_the_trending_item_imported()
    {
        var asin = $"B0{Guid.NewGuid():N}"[..10].ToUpperInvariant();
        var (amazonItem, walmartItem) = await SeedAsync(asin);
        var client = await ExtensionClientAsync();

        var response = await client.PostAsJsonAsync("/api/source-products/import", Import("Amazon", asin, $"https://www.amazon.com/dp/{asin}"));
        response.EnsureSuccessStatusCode();
        var sourceId = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("sourceProductId").GetGuid();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var linked = await db.TrendingItems.SingleAsync(x => x.Id == amazonItem);
        Assert.Equal(TrendingStatus.Imported, linked.Status);
        Assert.Equal(sourceId, linked.SourceProductId);
        Assert.NotNull(linked.StatusChangedAt);
        // Walmart có mã trùng nhưng khác nhà cung cấp → không đổi.
        Assert.Equal(TrendingStatus.New, (await db.TrendingItems.SingleAsync(x => x.Id == walmartItem)).Status);
    }

    [Fact]
    public async Task Import_with_unknown_id_changes_nothing()
    {
        var asin = $"B0{Guid.NewGuid():N}"[..10].ToUpperInvariant();
        var (amazonItem, _) = await SeedAsync(asin);
        var client = await ExtensionClientAsync();

        var other = $"B0{Guid.NewGuid():N}"[..10].ToUpperInvariant();
        (await client.PostAsJsonAsync("/api/source-products/import", Import("Amazon", other, $"https://www.amazon.com/dp/{other}"))).EnsureSuccessStatusCode();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(TrendingStatus.New, (await db.TrendingItems.SingleAsync(x => x.Id == amazonItem)).Status);
    }

    private async Task<(Guid Amazon, Guid Walmart)> SeedAsync(string id)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var amazon = new TrendingItem { Id = Guid.NewGuid(), Supplier = TrendingSupplier.AmazonUS, SupplierItemId = id, EbayItemId = Random.Shared.NextInt64(100000000000, 999999999999).ToString(), EbayUrl = "https://www.ebay.com/itm/1" };
        var walmart = new TrendingItem { Id = Guid.NewGuid(), Supplier = TrendingSupplier.Walmart, SupplierItemId = id, EbayItemId = Random.Shared.NextInt64(100000000000, 999999999999).ToString(), EbayUrl = "https://www.ebay.com/itm/2" };
        db.TrendingItems.AddRange(amazon, walmart);
        await db.SaveChangesAsync();
        return (amazon.Id, walmart.Id);
    }

    private async Task<HttpClient> ExtensionClientAsync()
    {
        var client = _factory.CreateClient();
        var token = await TestAuth.LoginAsync(client, CustomWebAppFactory.AdminEmail, CustomWebAppFactory.AdminPassword);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var teams = await client.GetFromJsonAsync<JsonElement>("/api/teams");
        var teamId = teams[0].GetProperty("id").GetGuid();
        var key = await client.PostAsJsonAsync("/api/api-keys", new { teamId, name = "trending-link" });
        key.EnsureSuccessStatusCode();
        var apiKey = (await key.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("apiKey").GetString()!;
        client.DefaultRequestHeaders.Authorization = null;
        client.DefaultRequestHeaders.Add("X-Api-Key", apiKey);
        return client;
    }

    private static object Import(string source, string id, string url) => new
    {
        source,
        sourceProductId = id,
        sourceUrl = url,
        title = "Men's Rogaine Extra Strength Topical Solution",
        description = "Hair regrowth",
        price = 29.97m,
        currency = "USD",
        images = new[] { "https://m.media-amazon.com/images/I/51O4mzOMl9L.jpg" },
        channel = "Dropship"
    };
}

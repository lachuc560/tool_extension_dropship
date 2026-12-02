using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

public class ProductPagingTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;
    public ProductPagingTests(CustomWebAppFactory factory) => _factory = factory;

    [Fact]
    public async Task Paging_preserves_legacy_and_counts_filtered_rows_before_slicing()
    {
        var (client, teamId, _, _) = await TestAuth.SeedListingContextAsync(_factory);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            for (var i = 0; i < 230; i++)
            {
                db.Products.Add(new Product { Id = Guid.NewGuid(), TeamId = teamId, Sku = $"PAGE-{i:000}", Title = $"Paging {i:000}", TagsJson = i < 75 ? "[\"paging\"]" : "[]" });
                db.SourceProducts.Add(new SourceProduct { Id = Guid.NewGuid(), TeamId = teamId, Source = "Paging", SourceProductId = $"source-{i:000}", Title = $"Paging {i:000}" });
            }
            await db.SaveChangesAsync();
        }
        var legacy = await client.GetFromJsonAsync<JsonElement>("/api/products?search=Paging");
        Assert.Equal(200, legacy.GetArrayLength());
        foreach (var (query, count, total) in new[] {
            ("search=Paging&page=1&pageSize=50", 50, 230), ("search=Paging&page=5&pageSize=50", 30, 230),
            ("search=Paging&page=1&pageSize=999", 200, 230), ("tag=paging&page=1&pageSize=50", 50, 75) })
        {
            var body = await client.GetFromJsonAsync<JsonElement>("/api/products?" + query);
            Assert.Equal(JsonValueKind.Object, body.ValueKind);
            Assert.Equal(total, body.GetProperty("total").GetInt32());
            Assert.Equal(count, body.GetProperty("items").GetArrayLength());
        }
        var sorted = await client.GetFromJsonAsync<JsonElement>("/api/products?search=Paging&page=1&sort=title&dir=asc");
        Assert.Equal("Paging 000", sorted.GetProperty("items")[0].GetProperty("title").GetString());
        var sourceLegacy = await client.GetFromJsonAsync<JsonElement>("/api/source-products?source=Paging");
        Assert.Equal(200, sourceLegacy.GetArrayLength());
        var sources = await client.GetFromJsonAsync<JsonElement>("/api/source-products?source=Paging&page=5&pageSize=50&sort=title&dir=asc");
        Assert.Equal(230, sources.GetProperty("total").GetInt32());
        Assert.Equal(30, sources.GetProperty("items").GetArrayLength());
        var search = await client.GetFromJsonAsync<JsonElement>("/api/source-products?page=1&search=source-001");
        Assert.Equal(1, search.GetProperty("total").GetInt32());
    }
    [Fact]
    public async Task Empty_foreign_team_and_invalid_page_sizes_remain_bounded()
    {
        using var scope = _factory.Services.CreateScope();
        var actor = new User { Id = Guid.NewGuid(), TeamId = Guid.NewGuid(), Role = UserRole.Employee };
        var products = scope.ServiceProvider.GetRequiredService<EbayManager.Api.Features.Products.ProductService>();
        var sources = scope.ServiceProvider.GetRequiredService<EbayManager.Api.Features.SourceProducts.SourceProductService>();
        var page = await products.ListAsync(actor, null, null, CancellationToken.None, page: -2, pageSize: 0);
        Assert.Equal(0, page.Total); Assert.Empty(page.Items); Assert.Equal(1, page.Page); Assert.Equal(10, page.PageSize);
        var sourcePage = await sources.ListAsync(actor, null, null, CancellationToken.None, page: 1, pageSize: 999);
        Assert.Equal(0, sourcePage.Total); Assert.Empty(sourcePage.Items); Assert.Equal(200, sourcePage.PageSize);
    }

}

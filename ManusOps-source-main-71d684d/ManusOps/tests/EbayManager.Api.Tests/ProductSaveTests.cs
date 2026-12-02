using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

public class ProductSaveTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public ProductSaveTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Invalid_aspect_does_not_delete_existing_images()
    {
        var (client, _, productId, _) = await TestAuth.SeedListingContextAsync(_factory);
        var before = await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}", TestAuth.Json);
        var originalUrl = before.GetProperty("images")[0].GetProperty("url").GetString();

        var tooLong = new string('x', 401);
        var response = await client.PutAsJsonAsync($"/api/products/{productId}", new
        {
            title = "Acme Steel Widget",
            sku = before.GetProperty("sku").GetString(),
            description = "A steel widget for daily use.",
            salePrice = 19.99,
            currency = "USD",
            quantity = 3,
            status = "Ready",
            imageUrls = new[] { "https://example.com/new.jpg" },
            aspects = new[] { new { name = "Brand", value = tooLong } }
        });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var images = await db.ProductImages.Where(i => i.ProductId == productId).ToListAsync();
        Assert.Contains(images, image => image.Url == originalUrl);
        Assert.DoesNotContain(images, image => image.Url == "https://example.com/new.jpg");
    }

    [Fact]
    public async Task Save_replaces_images_and_aspects_in_one_write()
    {
        var (client, _, productId, _) = await TestAuth.SeedListingContextAsync(_factory);
        var before = await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}", TestAuth.Json);
        var response = await client.PutAsJsonAsync($"/api/products/{productId}", new
        {
            title = "Acme Steel Widget",
            sku = before.GetProperty("sku").GetString(),
            description = "Updated copy.",
            salePrice = 22.5,
            currency = "USD",
            quantity = 4,
            status = "Ready",
            imageUrls = new[] { "https://example.com/one.jpg", "https://example.com/two.jpg" },
            aspects = new[] { new { name = "Brand", value = "Acme" }, new { name = "Color", value = "Silver" } }
        });
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode} {body}");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(2, await db.ProductImages.CountAsync(i => i.ProductId == productId));
        Assert.Equal(2, await db.ProductAspects.CountAsync(a => a.ProductId == productId));
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

public class AiSuggestionTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public AiSuggestionTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Description_suggestion_does_not_save_product()
    {
        var (client, _, productId, _) = await TestAuth.SeedListingContextAsync(_factory);
        string originalDescription;
        DateTimeOffset originalUpdated;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var product = await db.Products.AsNoTracking().FirstAsync(p => p.Id == productId);
            originalDescription = product.Description ?? string.Empty;
            originalUpdated = product.UpdatedAt;
        }

        var beforeCalls = _factory.FakeAi.DescriptionCalls;
        var response = await client.PostAsJsonAsync($"/api/products/{productId}/ai/description", new { });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json);
        Assert.Equal("Đề xuất AI — chưa lưu", body.GetProperty("label").GetString());
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("description").GetString()));
        Assert.True(_factory.FakeAi.DescriptionCalls > beforeCalls);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var product = await db.Products.AsNoTracking().FirstAsync(p => p.Id == productId);
            Assert.Equal(originalDescription, product.Description);
            Assert.Equal(originalUpdated, product.UpdatedAt);
        }
    }

    [Fact]
    public async Task Aspect_suggestion_does_not_save_and_reports_missing_required()
    {
        var (client, _, productId, _) = await TestAuth.SeedListingContextAsync(_factory);
        _factory.FakeAi.Aspects = new Dictionary<string, string> { ["Brand"] = "Acme" };
        // E2 tính cả ô đã có khi xác định thiếu; fixture phải thực sự thiếu Type để kiểm tra cảnh báo này.
        using (var setup = _factory.Services.CreateScope())
        {
            var setupDb = setup.ServiceProvider.GetRequiredService<AppDbContext>();
            setupDb.ProductAspects.RemoveRange(setupDb.ProductAspects.Where(a => a.ProductId == productId && a.Name == "Type"));
            await setupDb.SaveChangesAsync();
        }

        var response = await client.PostAsJsonAsync($"/api/products/{productId}/ai/aspects", new
        {
            marketplaceId = "EBAY_US",
            categoryId = "1234"
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json);
        Assert.Contains("Type", body.GetProperty("missingRequiredAspects").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal("EBAY_US", body.GetProperty("marketplaceId").GetString());

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var aspects = await db.ProductAspects.Where(a => a.ProductId == productId).Select(a => a.Name).ToListAsync();
        Assert.DoesNotContain("Color", aspects);
    }
}

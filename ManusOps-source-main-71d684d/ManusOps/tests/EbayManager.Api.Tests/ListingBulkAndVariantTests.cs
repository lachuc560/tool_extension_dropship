using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

public class ListingBulkAndVariantTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;
    private static readonly JsonSerializerOptions Json = TestAuth.Json;

    public ListingBulkAndVariantTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Bulk_create_is_idempotent_and_reports_per_item()
    {
        var (client, teamId, productId, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var secondProductId = await SeedProductAsync(teamId, "BULK2");

        object Payload(params Guid[] products) => new
        {
            productIds = products,
            targets = new[] { new { ebayAccountId = accountId, itemLocation = "San Jose, CA", merchantLocationKey = "loc-1", fulfillmentPolicyId = "F1", paymentPolicyId = "P1", returnPolicyId = "R1" } },
            marketplaceId = "EBAY_US",
            categoryId = "12345"
        };

        var first = await client.PostAsJsonAsync("/api/listings/bulk", Payload(productId, secondProductId));
        first.EnsureSuccessStatusCode();
        var body = await first.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Equal(2, body.GetProperty("created").GetInt32());
        Assert.Equal(0, body.GetProperty("failed").GetInt32());
        Assert.All(body.GetProperty("items").EnumerateArray(), i => Assert.Equal("Created", i.GetProperty("outcome").GetString()));

        // Bấm lần 2 → không tạo trùng, từng dòng báo SkippedDuplicate
        var second = await client.PostAsJsonAsync("/api/listings/bulk", Payload(productId, secondProductId));
        second.EnsureSuccessStatusCode();
        var retry = await second.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Equal(0, retry.GetProperty("created").GetInt32());
        Assert.Equal(2, retry.GetProperty("skipped").GetInt32());

        // Product không tồn tại → dòng đó Error, không phá cả batch
        var mixed = await client.PostAsJsonAsync("/api/listings/bulk", Payload(Guid.NewGuid()));
        mixed.EnsureSuccessStatusCode();
        var mixedBody = await mixed.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Equal(1, mixedBody.GetProperty("failed").GetInt32());
        Assert.Equal("Error", mixedBody.GetProperty("items")[0].GetProperty("outcome").GetString());
    }

    [Fact]
    public async Task Listing_draft_rejects_unreviewed_extension_product()
    {
        var (client, teamId, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var bearer = client.DefaultRequestHeaders.Authorization;
        var keyResponse = await client.PostAsJsonAsync("/api/api-keys", new { teamId, name = "extension-listing-guard" });
        keyResponse.EnsureSuccessStatusCode();
        var key = (await keyResponse.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("apiKey").GetString()!;

        client.DefaultRequestHeaders.Authorization = null;
        client.DefaultRequestHeaders.Add("X-Api-Key", key);
        var importedResponse = await client.PostAsJsonAsync("/api/source-products/import", new
        {
            source = "Walmart",
            sourceProductId = $"guard-{Guid.NewGuid():N}",
            sourceUrl = "https://www.walmart.com/ip/test/123456789",
            title = "Product waiting for review",
            description = "Source description",
            price = 12.99m,
            currency = "USD",
            images = new[] { "https://i5.walmartimages.com/asr/guard.jpg" },
            channel = "Dropship"
        });
        importedResponse.EnsureSuccessStatusCode();
        var productId = (await importedResponse.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("productId").GetGuid();

        client.DefaultRequestHeaders.Remove("X-Api-Key");
        client.DefaultRequestHeaders.Authorization = bearer;
        var listing = await client.PostAsJsonAsync("/api/listings", new
        {
            productId,
            ebayAccountId = accountId,
            marketplaceId = "EBAY_US",
            categoryId = "12345",
            itemLocation = "San Jose, CA",
            merchantLocationKey = "loc-1",
            fulfillmentPolicyId = "F1",
            paymentPolicyId = "P1",
            returnPolicyId = "R1"
        });

        Assert.Equal(HttpStatusCode.Conflict, listing.StatusCode);
        Assert.Contains("chưa sẵn sàng", await listing.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Bulk_price_formula_and_validation()
    {
        var (client, teamId, _, _) = await TestAuth.SeedListingContextAsync(_factory);
        var productId = await SeedProductAsync(teamId, "PRICE1", salePrice: 20.00m);

        var percent = await client.PostAsJsonAsync("/api/products/bulk-price", new
        {
            productIds = new[] { productId },
            mode = "Percent",
            value = 10m
        });
        percent.EnsureSuccessStatusCode();
        var body = await percent.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Equal(1, body.GetProperty("changed").GetInt32());
        Assert.Equal("22", body.GetProperty("items")[0].GetProperty("after").GetString());

        var product = await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}");
        Assert.Equal(22.00m, product.GetProperty("salePrice").GetDecimal());

        // Set về 0 → dòng lỗi, không đổi giá
        var invalid = await client.PostAsJsonAsync("/api/products/bulk-price", new
        {
            productIds = new[] { productId },
            mode = "Set",
            value = 0m
        });
        invalid.EnsureSuccessStatusCode();
        var invalidBody = await invalid.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Equal(1, invalidBody.GetProperty("failed").GetInt32());
        var unchanged = await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}");
        Assert.Equal(22.00m, unchanged.GetProperty("salePrice").GetDecimal());
    }

    [Fact]
    public async Task Bulk_text_preview_does_not_save_apply_does()
    {
        var (client, teamId, _, _) = await TestAuth.SeedListingContextAsync(_factory);
        var productId = await SeedProductAsync(teamId, "TEXT1", title: "Acme Steel Widget Pro");

        var preview = await client.PostAsJsonAsync("/api/products/bulk-text", new
        {
            productIds = new[] { productId },
            find = "Steel",
            replace = "Titanium",
            target = "Title",
            apply = false
        });
        preview.EnsureSuccessStatusCode();
        var previewBody = await preview.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.False(previewBody.GetProperty("applied").GetBoolean());
        Assert.Equal("Acme Titanium Widget Pro", previewBody.GetProperty("items")[0].GetProperty("after").GetString());
        var afterPreview = await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}");
        Assert.Equal("Acme Steel Widget Pro", afterPreview.GetProperty("title").GetString());

        var apply = await client.PostAsJsonAsync("/api/products/bulk-text", new
        {
            productIds = new[] { productId },
            find = "Steel",
            replace = "Titanium",
            target = "Title",
            apply = true
        });
        apply.EnsureSuccessStatusCode();
        var applied = await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}");
        Assert.Equal("Acme Titanium Widget Pro", applied.GetProperty("title").GetString());

        // Không khớp → NoMatch, không đổi
        var noMatch = await client.PostAsJsonAsync("/api/products/bulk-text", new
        {
            productIds = new[] { productId },
            find = "KhongCoChuoiNay",
            replace = "x",
            target = "Title",
            apply = true
        });
        var noMatchBody = await noMatch.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Equal(1, noMatchBody.GetProperty("skipped").GetInt32());
    }

    [Fact]
    public async Task Variants_matrix_replace_and_validate()
    {
        var (client, teamId, _, _) = await TestAuth.SeedListingContextAsync(_factory);
        var productId = await SeedProductAsync(teamId, "VAR1");

        var saved = await client.PutAsJsonAsync($"/api/products/{productId}/variants", new
        {
            variants = new[]
            {
                new { size = "M", color = "Black", sku = "VAR1-M-BLK", salePrice = 19.99m, listPrice = (decimal?)24.99m, costPrice = (decimal?)6.5m, quantity = 10, imageUrl = (string?)null },
                new { size = "L", color = "Black", sku = "VAR1-L-BLK", salePrice = 21.99m, listPrice = (decimal?)null, costPrice = (decimal?)null, quantity = 5, imageUrl = (string?)null }
            }
        });
        saved.EnsureSuccessStatusCode();
        var listed = await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}/variants");
        Assert.Equal(2, listed.GetArrayLength());
        Assert.Equal("VAR1-M-BLK", listed[0].GetProperty("sku").GetString());

        // SKU trùng trong payload → 400
        var duplicate = await client.PutAsJsonAsync($"/api/products/{productId}/variants", new
        {
            variants = new[]
            {
                new { size = "M", color = "Black", sku = "DUP-1", salePrice = 10m, quantity = 1 },
                new { size = "L", color = "Black", sku = "dup-1", salePrice = 10m, quantity = 1 }
            }
        });
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);

        // PUT là replace toàn bộ ma trận
        var replaced = await client.PutAsJsonAsync($"/api/products/{productId}/variants", new
        {
            variants = new[] { new { size = "S", color = "White", sku = "VAR1-S-WHT", salePrice = 18.99m, quantity = 3 } }
        });
        replaced.EnsureSuccessStatusCode();
        var afterReplace = await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}/variants");
        Assert.Equal(1, afterReplace.GetArrayLength());
        Assert.Equal("VAR1-S-WHT", afterReplace[0].GetProperty("sku").GetString());
    }

    private async Task<Guid> SeedProductAsync(Guid teamId, string skuPrefix, decimal salePrice = 19.99m, string title = "Acme Steel Widget")
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var product = new Product
        {
            Id = Guid.NewGuid(),
            TeamId = teamId,
            Sku = $"{skuPrefix}{Guid.NewGuid():N}"[..12].ToUpperInvariant(),
            Title = title,
            Description = "A widget for daily use.",
            SalePrice = salePrice,
            Currency = "USD",
            Quantity = 3,
            Status = ProductStatus.Ready,
            HasUserEdits = true
        };
        product.Images.Add(new ProductImage { Id = Guid.NewGuid(), ProductId = product.Id, Url = "https://example.com/widget.jpg", SortOrder = 0 });
        db.Products.Add(product);
        await db.SaveChangesAsync();
        return product.Id;
    }
}

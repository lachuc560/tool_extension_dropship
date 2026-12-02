using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Integrations.Images;
using EbayManager.Api.Features.Products;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

public class ImageProcessingTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public ImageProcessingTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public void Normalizer_strips_exif()
    {
        var normalizer = new ImageNormalizer();
        var withExif = FakeImageDownloader.CreateJpeg(includeExif: true);
        Assert.True(normalizer.HasExif(withExif));
        var cleaned = normalizer.ToCleanJpeg(withExif);
        Assert.False(normalizer.HasExif(cleaned));
        Assert.DoesNotContain("AmazonOriginCamera"u8.ToArray(), cleaned);
    }

    [Fact]
    public async Task Amazon_source_is_allowed()
    {
        var (client, apiKey, _) = await ReadyAsync();
        client.DefaultRequestHeaders.Remove("Authorization");
        client.DefaultRequestHeaders.Add("X-Api-Key", apiKey);
        var response = await client.PostAsJsonAsync("/api/source-products/import", new
        {
            source = "Amazon",
            sourceProductId = "B0TESTASIN1",
            sourceUrl = "https://www.amazon.com/dp/B0TESTASIN1",
            title = "Stainless Bottle",
            description = "A bottle",
            price = 19.99,
            currency = "USD",
            images = new[] { "https://m.media-amazon.com/images/I/test.jpg" }
        });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Equal("created", body.GetProperty("result").GetString());
    }

    [Fact]
    public async Task Process_images_uses_ai_for_main_and_cloudflare_for_gallery()
    {
        var (client, apiKey, token) = await ReadyAsync();
        client.DefaultRequestHeaders.Remove("Authorization");
        client.DefaultRequestHeaders.Add("X-Api-Key", apiKey);
        var imported = await (await client.PostAsJsonAsync("/api/source-products/import", new
        {
            source = "Zoro",
            sourceProductId = $"zoro-{Guid.NewGuid():N}",
            sourceUrl = "https://www.zoro.com/item/12345678",
            title = "Hex Bolt Pack",
            price = 8.5,
            currency = "USD",
            images = new[]
            {
                "https://www.zoro.com/static/main.jpg",
                "https://www.zoro.com/static/side.jpg"
            }
        })).Content.ReadFromJsonAsync<JsonElement>(Json);

        client.DefaultRequestHeaders.Remove("X-Api-Key");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var converted = await client.PostAsJsonAsync($"/api/source-products/{imported.GetProperty("sourceProductId").GetGuid()}/convert", new { });
        converted.EnsureSuccessStatusCode();
        var productId = (await converted.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("productId").GetGuid();

        var processed = await client.PostAsJsonAsync($"/api/products/{productId}/process-images", new { });
        processed.EnsureSuccessStatusCode();
        var result = await processed.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.True(result.GetProperty("usedAiForMain").GetBoolean());
        Assert.Equal(2, result.GetProperty("processedCount").GetInt32());

        var images = result.GetProperty("product").GetProperty("images").EnumerateArray().OrderBy(i => i.GetProperty("sortOrder").GetInt32()).ToList();
        Assert.Equal("AiMain", images[0].GetProperty("processing").GetString());
        Assert.Equal("Cloudflare", images[1].GetProperty("processing").GetString());
        foreach (var image in images)
        {
            var url = image.GetProperty("url").GetString()!;
            Assert.StartsWith("https://imagedelivery.net/", url);
            Assert.DoesNotContain("zoro.com", url, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("amazon.com", url, StringComparison.OrdinalIgnoreCase);
        }

        Assert.True(_factory.FakeAiPhotos.Calls >= 1);
        Assert.Contains(_factory.FakeHost.Files.Values, bytes => bytes.Length > 0);
    }

    [Fact]
    public async Task Import_enrichment_rehosts_images_and_waits_for_human_ai_approval()
    {
        var mainPhotoCallsBefore = _factory.FakeAiPhotos.Calls;
        var (client, apiKey, token) = await ReadyAsync();
        client.DefaultRequestHeaders.Remove("Authorization");
        client.DefaultRequestHeaders.Add("X-Api-Key", apiKey);
        var response = await client.PostAsJsonAsync("/api/source-products/import", new
        {
            source = "Amazon",
            sourceProductId = $"B0{Guid.NewGuid():N}"[..10].ToUpperInvariant(),
            sourceUrl = "https://www.amazon.com/dp/B012345678",
            title = "Original Stainless Bottle",
            description = "Original source description",
            price = 19.99m,
            currency = "USD",
            images = new[] { "https://m.media-amazon.com/images/I/test.jpg" },
            itemSpecifics = new Dictionary<string, string> { ["Brand"] = "Source Brand" },
            channel = "Dropship"
        });
        response.EnsureSuccessStatusCode();
        var imported = await response.Content.ReadFromJsonAsync<JsonElement>(Json);
        var productId = imported.GetProperty("productId").GetGuid();

        using (var scope = _factory.Services.CreateScope())
        {
            var enrichment = scope.ServiceProvider.GetRequiredService<ProductEnrichmentService>();
            await enrichment.ProcessAsync(productId, CancellationToken.None);
        }

        client.DefaultRequestHeaders.Remove("X-Api-Key");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var product = await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}");
        Assert.Equal("Ready", product.GetProperty("imageProcessingStatus").GetString());
        Assert.Equal("Ready", product.GetProperty("aiProcessingStatus").GetString());
        Assert.Equal("NeedsReview", product.GetProperty("enrichmentStatus").GetString());
        Assert.False(product.GetProperty("canCreateListing").GetBoolean());
        Assert.Equal(_factory.FakeAi.SeoTitle, product.GetProperty("aiSuggestedTitle").GetString());
        Assert.StartsWith("https://imagedelivery.net/", product.GetProperty("images")[0].GetProperty("url").GetString());
        Assert.Equal(mainPhotoCallsBefore, _factory.FakeAiPhotos.Calls);

        var apply = await client.PostAsJsonAsync($"/api/products/{productId}/ai/apply", new { });
        if (!apply.IsSuccessStatusCode) throw new InvalidOperationException(await apply.Content.ReadAsStringAsync());
        var approved = await apply.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Equal("ReadyToList", approved.GetProperty("enrichmentStatus").GetString());
        Assert.True(approved.GetProperty("canCreateListing").GetBoolean());
        Assert.Equal(_factory.FakeAi.SeoTitle, approved.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Partial_image_failure_blocks_listing_and_retry_only_redoes_failed_images()
    {
        var (client, apiKey, token) = await ReadyAsync();
        client.DefaultRequestHeaders.Remove("Authorization");
        client.DefaultRequestHeaders.Add("X-Api-Key", apiKey);
        var goodUrl = $"https://m.media-amazon.com/images/I/good-{Guid.NewGuid():N}.jpg";
        var badUrl = $"https://m.media-amazon.com/images/I/bad-{Guid.NewGuid():N}.jpg";
        var response = await client.PostAsJsonAsync("/api/source-products/import", new
        {
            source = "Amazon",
            sourceProductId = $"B0{Guid.NewGuid():N}"[..10].ToUpperInvariant(),
            sourceUrl = "https://www.amazon.com/dp/B012345679",
            title = "Partial Failure Bottle",
            price = 9.99m,
            currency = "USD",
            images = new[] { goodUrl, badUrl },
            channel = "Dropship"
        });
        response.EnsureSuccessStatusCode();
        var productId = (await response.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("productId").GetGuid();

        _factory.FakeImages.FailUrls.Add(badUrl);
        try
        {
            using var scope = _factory.Services.CreateScope();
            var enrichment = scope.ServiceProvider.GetRequiredService<ProductEnrichmentService>();
            // Lỗi một phần phải ném lỗi để Hangfire retry, không được coi là thành công.
            await Assert.ThrowsAsync<InvalidOperationException>(() => enrichment.ProcessAsync(productId, CancellationToken.None));
        }
        finally
        {
            _factory.FakeImages.FailUrls.Remove(badUrl);
        }

        client.DefaultRequestHeaders.Remove("X-Api-Key");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var product = await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}");
        Assert.Equal("Failed", product.GetProperty("imageProcessingStatus").GetString());
        Assert.Equal("NeedsAttention", product.GetProperty("enrichmentStatus").GetString());
        Assert.False(product.GetProperty("canCreateListing").GetBoolean());
        Assert.Contains("1/2", product.GetProperty("imageProcessingError").GetString());
        var images = product.GetProperty("images").EnumerateArray().OrderBy(i => i.GetProperty("sortOrder").GetInt32()).ToList();
        Assert.Equal("Cloudflare", images[0].GetProperty("processing").GetString());
        Assert.StartsWith("https://imagedelivery.net/", images[0].GetProperty("url").GetString());
        Assert.Equal("Failed", images[1].GetProperty("processing").GetString());
        Assert.Equal(badUrl, images[1].GetProperty("url").GetString());

        var uploadsAfterFirstRun = _factory.FakeHost.Files.Count;
        var retry = await client.PostAsync($"/api/products/{productId}/enrichment/retry", null);
        Assert.Equal(System.Net.HttpStatusCode.Accepted, retry.StatusCode);
        using (var scope = _factory.Services.CreateScope())
        {
            var enrichment = scope.ServiceProvider.GetRequiredService<ProductEnrichmentService>();
            await enrichment.ProcessAsync(productId, CancellationToken.None);
        }

        var healed = await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}");
        Assert.Equal("Ready", healed.GetProperty("imageProcessingStatus").GetString());
        Assert.Null(healed.GetProperty("imageProcessingError").GetString());
        Assert.All(healed.GetProperty("images").EnumerateArray(), image =>
        {
            Assert.Equal("Cloudflare", image.GetProperty("processing").GetString());
            Assert.StartsWith("https://imagedelivery.net/", image.GetProperty("url").GetString());
        });
        // Chỉ ảnh lỗi được upload lại; ảnh đã rehost không tạo bản sao Cloudflare mới.
        Assert.Equal(uploadsAfterFirstRun + 1, _factory.FakeHost.Files.Count);
    }

    [Fact]
    public async Task Publish_rejects_listing_whose_images_are_not_rehosted()
    {
        var (client, _, productId, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var image = db.ProductImages.First(i => i.ProductId == productId);
            image.Processing = "Pending";
            await db.SaveChangesAsync();
        }

        var listingId = await TestAuth.CreateDraftAsync(client, productId, accountId);
        var publish = await client.PostAsync($"/api/listings/{listingId}/publish", null);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, publish.StatusCode);
        var body = await publish.Content.ReadAsStringAsync();
        Assert.Contains("images", body);
        Assert.Contains("rehost", body);
    }

    [Fact]
    public async Task Manual_save_keeps_rehost_state_for_unchanged_image_urls()
    {
        var (client, _, productId, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        _ = accountId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var image = db.ProductImages.First(i => i.ProductId == productId);
            image.Processing = "Failed";
            image.OriginalUrl = "https://source.example/original.jpg";
            await db.SaveChangesAsync();
        }

        var current = await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}");
        var save = await client.PutAsJsonAsync($"/api/products/{productId}", new
        {
            title = current.GetProperty("title").GetString(),
            sku = current.GetProperty("sku").GetString(),
            description = "Edited by hand",
            salePrice = 19.99m,
            currency = "USD",
            quantity = 3,
            status = "Ready",
            imageUrls = new[] { "https://example.com/widget.jpg", "https://example.com/new-extra.jpg" },
            aspects = new[] { new { name = "Brand", value = "Acme" } }
        });
        save.EnsureSuccessStatusCode();
        var saved = await save.Content.ReadFromJsonAsync<JsonElement>(Json);
        var images = saved.GetProperty("images").EnumerateArray().OrderBy(i => i.GetProperty("sortOrder").GetInt32()).ToList();
        Assert.Equal("Failed", images[0].GetProperty("processing").GetString());
        Assert.Equal("https://source.example/original.jpg", images[0].GetProperty("originalUrl").GetString());
        Assert.Equal("Original", images[1].GetProperty("processing").GetString());
    }

    private async Task<(HttpClient Client, string ApiKey, string Token)> ReadyAsync()
    {
        var client = _factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new
        {
            email = CustomWebAppFactory.AdminEmail,
            password = CustomWebAppFactory.AdminPassword
        });
        login.EnsureSuccessStatusCode();
        var loginBody = await login.Content.ReadFromJsonAsync<JsonElement>(Json);
        var token = loginBody.GetProperty("accessToken").GetString()!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var teams = await client.GetFromJsonAsync<JsonElement>("/api/teams");
        Guid teamId;
        if (teams.GetArrayLength() == 0)
        {
            var created = await client.PostAsJsonAsync("/api/teams", new { name = $"Img {Guid.NewGuid():N}"[..16] });
            created.EnsureSuccessStatusCode();
            teamId = (await created.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("id").GetGuid();
        }
        else
        {
            teamId = teams[0].GetProperty("id").GetGuid();
        }
        var keyResponse = await client.PostAsJsonAsync("/api/api-keys", new { teamId, name = "img" });
        keyResponse.EnsureSuccessStatusCode();
        var keyBody = await keyResponse.Content.ReadFromJsonAsync<JsonElement>(Json);
        return (client, keyBody.GetProperty("apiKey").GetString()!, token);
    }
}

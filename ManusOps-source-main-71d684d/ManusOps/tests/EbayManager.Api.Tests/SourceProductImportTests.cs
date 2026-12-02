using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

public class SourceProductImportTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public SourceProductImportTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Import_rejects_private_image_urls_and_http()
    {
        var (client, apiKey, _) = await ReadyAsync();
        client.DefaultRequestHeaders.Remove("Authorization");
        client.DefaultRequestHeaders.Add("X-Api-Key", apiKey);

        var response = await client.PostAsJsonAsync("/api/source-products/import", ValidImport() with
        {
            Images = ["https://127.0.0.1/secret.jpg", "http://walmart.com/a.jpg"]
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("images", body);
        Assert.DoesNotContain(apiKey, body);
    }

    [Fact]
    public async Task Import_pod_accepts_etsy_and_rejects_dropship_only_sources()
    {
        var (client, apiKey, _) = await ReadyAsync();
        client.DefaultRequestHeaders.Remove("Authorization");
        client.DefaultRequestHeaders.Add("X-Api-Key", apiKey);

        var etsy = await client.PostAsJsonAsync("/api/source-products/import", new
        {
            source = "Etsy",
            sourceProductId = $"etsy-{Guid.NewGuid():N}",
            sourceUrl = "https://www.etsy.com/listing/123456789/graphic-tee",
            title = "Graphic Cotton Tee",
            description = "A cotton tee",
            price = 14.99m,
            currency = "USD",
            images = new[] { "https://i.etsystatic.com/12345/r/il/tee.jpg" },
            channel = "Pod",
            podKind = "TShirt2D"
        });
        etsy.EnsureSuccessStatusCode();
        var created = await etsy.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Equal("created", created.GetProperty("result").GetString());

        var walmartAsPod = await client.PostAsJsonAsync("/api/source-products/import", new
        {
            source = "Walmart",
            sourceProductId = $"wm-{Guid.NewGuid():N}",
            sourceUrl = "https://www.walmart.com/ip/test/123456789",
            title = "Graphic Cotton Tee",
            description = "A cotton tee",
            price = 14.99m,
            currency = "USD",
            images = new[] { "https://i5.walmartimages.com/asr/tee.jpg" },
            channel = "Pod",
            podKind = "TShirt2D"
        });
        Assert.Equal(HttpStatusCode.BadRequest, walmartAsPod.StatusCode);
        Assert.Contains("source", await walmartAsPod.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Import_dropship_rejects_pod_only_sources()
    {
        var (client, apiKey, _) = await ReadyAsync();
        client.DefaultRequestHeaders.Remove("Authorization");
        client.DefaultRequestHeaders.Add("X-Api-Key", apiKey);

        var etsyAsDropship = await client.PostAsJsonAsync("/api/source-products/import", new
        {
            source = "Etsy",
            sourceProductId = $"etsy-ds-{Guid.NewGuid():N}",
            sourceUrl = "https://www.etsy.com/listing/123456789/graphic-tee",
            title = "Graphic Cotton Tee",
            description = "A cotton tee",
            price = 14.99m,
            currency = "USD",
            images = new[] { "https://i.etsystatic.com/12345/r/il/tee.jpg" },
            channel = "Dropship"
        });
        Assert.Equal(HttpStatusCode.BadRequest, etsyAsDropship.StatusCode);
        Assert.Contains("source", await etsyAsDropship.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("LotusBay")]
    [InlineData("WilliamsSonoma")]
    public async Task Import_dropship_rejects_removed_sources(string source)
    {
        var (client, apiKey, _) = await ReadyAsync();
        client.DefaultRequestHeaders.Remove("Authorization");
        client.DefaultRequestHeaders.Add("X-Api-Key", apiKey);

        var response = await client.PostAsJsonAsync("/api/source-products/import", ValidImport() with
        {
            Source = source,
            SourceProductId = $"removed-{Guid.NewGuid():N}"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("source", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Import_creates_product_draft_immediately_with_crawled_aspects()
    {
        var (client, apiKey, token) = await ReadyAsync();
        client.DefaultRequestHeaders.Remove("Authorization");
        client.DefaultRequestHeaders.Add("X-Api-Key", apiKey);
        var payload = new
        {
            source = "Walmart",
            sourceProductId = $"direct-{Guid.NewGuid():N}",
            sourceUrl = "https://www.walmart.com/ip/test/123456789",
            title = "Stainless Mixing Bowl",
            description = "A kitchen bowl",
            price = 12.99m,
            currency = "USD",
            images = new[] { "https://i5.walmartimages.com/asr/bowl.jpg" },
            itemSpecifics = new Dictionary<string, string>
            {
                ["Brand"] = "Acme",
                ["Material"] = "Stainless steel"
            },
            channel = "Dropship"
        };

        var first = await client.PostAsJsonAsync("/api/source-products/import", payload);
        first.EnsureSuccessStatusCode();
        var created = await first.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Equal("created", created.GetProperty("result").GetString());
        var productId = created.GetProperty("productId").GetGuid();
        Assert.NotEqual(Guid.Empty, productId);

        client.DefaultRequestHeaders.Remove("X-Api-Key");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var product = await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}");
        Assert.Equal("Draft", product.GetProperty("status").GetString());
        Assert.Equal("Processing", product.GetProperty("enrichmentStatus").GetString());
        Assert.Equal("Pending", product.GetProperty("imageProcessingStatus").GetString());
        Assert.Equal("Pending", product.GetProperty("aiProcessingStatus").GetString());
        Assert.Equal("Walmart", product.GetProperty("source").GetString());
        Assert.Equal(payload.sourceUrl, product.GetProperty("sourceUrl").GetString());
        Assert.False(string.IsNullOrWhiteSpace(product.GetProperty("sourceFingerprint").GetString()));
        Assert.NotEqual(Guid.Empty, product.GetProperty("importedByUserId").GetGuid());
        Assert.NotEqual(default, product.GetProperty("importedAt").GetDateTimeOffset());
        // Nhiều nhân viên crawl chung kho: danh sách và chi tiết snapshot phải ghi tên người nhập.
        var snapshot = await client.GetFromJsonAsync<JsonElement>($"/api/source-products/{created.GetProperty("sourceProductId").GetGuid()}");
        Assert.False(string.IsNullOrWhiteSpace(snapshot.GetProperty("importedByName").GetString()));
        var listed = await client.GetFromJsonAsync<JsonElement>("/api/source-products?channel=Dropship");
        var row = listed.EnumerateArray().Single(item => item.GetProperty("id").GetGuid() == created.GetProperty("sourceProductId").GetGuid());
        Assert.Equal(snapshot.GetProperty("importedByName").GetString(), row.GetProperty("importedByName").GetString());
        Assert.Contains(product.GetProperty("aspects").EnumerateArray(), row =>
            row.GetProperty("name").GetString() == "Brand" && row.GetProperty("value").GetString() == "Acme");
    }

    [Fact]
    public async Task Import_allows_duplicate_source_and_creates_separate_products()
    {
        var (client, apiKey, _) = await ReadyAsync();
        client.DefaultRequestHeaders.Remove("Authorization");
        client.DefaultRequestHeaders.Add("X-Api-Key", apiKey);
        var payload = ValidImport() with { SourceProductId = $"duplicate-{Guid.NewGuid():N}" };

        var firstResponse = await client.PostAsJsonAsync("/api/source-products/import", payload);
        var secondResponse = await client.PostAsJsonAsync("/api/source-products/import", payload);
        firstResponse.EnsureSuccessStatusCode();
        secondResponse.EnsureSuccessStatusCode();
        var first = await firstResponse.Content.ReadFromJsonAsync<JsonElement>(Json);
        var second = await secondResponse.Content.ReadFromJsonAsync<JsonElement>(Json);

        Assert.Equal("created", first.GetProperty("result").GetString());
        Assert.Equal("created", second.GetProperty("result").GetString());
        Assert.NotEqual(first.GetProperty("sourceProductId").GetGuid(), second.GetProperty("sourceProductId").GetGuid());
        Assert.NotEqual(first.GetProperty("productId").GetGuid(), second.GetProperty("productId").GetGuid());
    }

    [Fact]
    public async Task Import_amazon_extractor_090_preserves_vnd_price_and_variant_array()
    {
        var (client, apiKey, token) = await ReadyAsync();
        client.DefaultRequestHeaders.Remove("Authorization");
        client.DefaultRequestHeaders.Add("X-Api-Key", apiKey);
        var payload = new
        {
            source = "Amazon",
            sourceProductId = "B0DR9Q1Q6L",
            sourceUrl = "https://www.amazon.com/dp/B0DR9Q1Q6L",
            title = "Cotton Shirt",
            description = "Soft cotton fabric\nMachine washable",
            price = 1173262m,
            currency = "VND",
            images = new[]
            {
                "https://m.media-amazon.com/images/I/shirt-front.jpg",
                "https://m.media-amazon.com/images/I/shirt-back.jpg",
                "https://m.media-amazon.com/images/I/shirt-detail.jpg"
            },
            variants = new[]
            {
                new { name = "Color", values = new[] { "Black", "White", "Blue" } },
                new { name = "Size", values = new[] { "Large" } }
            },
            itemSpecifics = new Dictionary<string, string>
            {
                ["Brand"] = "Acme",
                ["Color"] = "Black",
                ["Item model number"] = "SHIRT-001",
                ["ASIN"] = "B0DR9Q1Q6L"
            },
            raw = new
            {
                jsonLd = (object?)null,
                url = "https://www.amazon.com/dp/B0DR9Q1Q6L",
                host = "www.amazon.com",
                extractorVersion = "0.9.0",
                capturedAt = "2026-09-04T10:00:00.000Z"
            },
            channel = "Dropship"
        };

        var response = await client.PostAsJsonAsync("/api/source-products/import", payload);
        Assert.Contains(response.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Created });
        var imported = await response.Content.ReadFromJsonAsync<JsonElement>(Json);
        var sourceId = imported.GetProperty("sourceProductId").GetGuid();
        var productId = imported.GetProperty("productId").GetGuid();

        client.DefaultRequestHeaders.Remove("X-Api-Key");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var snapshot = await client.GetFromJsonAsync<JsonElement>($"/api/source-products/{sourceId}");
        Assert.Equal("VND", snapshot.GetProperty("currency").GetString());
        Assert.Equal(1173262m, snapshot.GetProperty("price").GetDecimal());
        Assert.True(snapshot.GetProperty("hasVariants").GetBoolean());
        Assert.Equal("Dropship", snapshot.GetProperty("channel").GetString());
        var variants = snapshot.GetProperty("variants");
        Assert.Equal(JsonValueKind.Array, variants.ValueKind);
        Assert.Equal(payload.variants.Length, variants.GetArrayLength());
        for (var i = 0; i < payload.variants.Length; i++)
        {
            Assert.Equal(payload.variants[i].name, variants[i].GetProperty("name").GetString());
            Assert.Equal(payload.variants[i].values,
                variants[i].GetProperty("values").EnumerateArray().Select(value => value.GetString()));
        }

        var product = await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}");
        Assert.Equal(["Acme", "VND-Check"], product.GetProperty("tags").EnumerateArray().Select(t => t.GetString()!).ToArray());
    }

    [Fact]
    public async Task Get_returns_crawled_snapshot_fields()
    {
        var (client, apiKey, token) = await ReadyAsync();
        client.DefaultRequestHeaders.Remove("Authorization");
        client.DefaultRequestHeaders.Add("X-Api-Key", apiKey);
        var payload = new
        {
            source = "Walmart",
            sourceProductId = $"snap-{Guid.NewGuid():N}",
            sourceUrl = "https://www.walmart.com/ip/test/123456789",
            title = "Stainless Mixing Bowl",
            description = "A kitchen bowl",
            price = 12.99m,
            currency = "USD",
            images = new[] { "https://i5.walmartimages.com/asr/bowl.jpg" },
            variants = new { Color = new[] { "Red", "Blue" } },
            raw = new { url = "https://www.walmart.com/ip/test/123456789", host = "www.walmart.com" }
        };
        var imported = await (await client.PostAsJsonAsync("/api/source-products/import", payload))
            .Content.ReadFromJsonAsync<JsonElement>(Json);
        var sourceId = imported.GetProperty("sourceProductId").GetGuid();

        client.DefaultRequestHeaders.Remove("X-Api-Key");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var snapshot = await client.GetFromJsonAsync<JsonElement>($"/api/source-products/{sourceId}");
        Assert.Equal("A kitchen bowl", snapshot.GetProperty("description").GetString());
        Assert.Equal("https://www.walmart.com/ip/test/123456789", snapshot.GetProperty("sourceUrl").GetString());
        Assert.True(snapshot.GetProperty("images").GetArrayLength() > 0);
        Assert.True(snapshot.GetProperty("hasVariants").GetBoolean());
        Assert.Equal(JsonValueKind.Object, snapshot.GetProperty("variants").ValueKind);
        Assert.Equal(JsonValueKind.Object, snapshot.GetProperty("raw").ValueKind);
        var color = snapshot.GetProperty("variants").TryGetProperty("Color", out var colorPascal)
            ? colorPascal
            : snapshot.GetProperty("variants").GetProperty("color");
        Assert.Contains("Red", color.EnumerateArray().Select(v => v.GetString()));
    }

    [Fact]
    public async Task Team_b_cannot_read_team_a_source_product()
    {
        var (client, apiKey, token) = await ReadyAsync();
        client.DefaultRequestHeaders.Remove("Authorization");
        client.DefaultRequestHeaders.Add("X-Api-Key", apiKey);
        var imported = await (await client.PostAsJsonAsync("/api/source-products/import", ValidImport() with
        {
            SourceProductId = $"iso-{Guid.NewGuid():N}"
        })).Content.ReadFromJsonAsync<JsonElement>(Json);
        var sourceId = imported.GetProperty("sourceProductId").GetGuid();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var hasher = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.IPasswordHasher<User>>();
            var teamB = new Team { Id = Guid.NewGuid(), Name = $"Iso B {Guid.NewGuid():N}"[..18], IsActive = true };
            db.Teams.Add(teamB);
            var adminB = new User
            {
                Id = Guid.NewGuid(),
                TeamId = teamB.Id,
                Email = $"iso-b-{Guid.NewGuid():N}@example.com",
                DisplayName = "B",
                Role = UserRole.TeamAdmin,
                IsActive = true
            };
            adminB.PasswordHash = hasher.HashPassword(adminB, "TeamAdminPassword123");
            db.Users.Add(adminB);
            await db.SaveChangesAsync();

            var other = _factory.CreateClient();
            var login = await other.PostAsJsonAsync("/api/auth/login", new { email = adminB.Email, password = "TeamAdminPassword123" });
            var body = await login.Content.ReadFromJsonAsync<JsonElement>(Json);
            other.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.GetProperty("accessToken").GetString());
            Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/source-products/{sourceId}")).StatusCode);
        }
    }

    [Fact]
    public async Task Import_pod_and_dropship_extension_091_real_page_payloads_end_to_end()
    {
        // Payload lấy từ extractor 0.9.1 chạy trên trang thật ngày 2026-09-06 (Amazon B0D3VHRVDC layout "Product facts", Zoro G512176320).
        var (client, apiKey, token) = await ReadyAsync();
        client.DefaultRequestHeaders.Remove("Authorization");
        client.DefaultRequestHeaders.Add("X-Api-Key", apiKey);

        var pod = new
        {
            source = "Amazon",
            sourceProductId = "B0D3VHRVDC",
            sourceUrl = "https://www.amazon.com/dp/B0D3VHRVDC",
            title = "KEEPSHOWING Mens Oversized T Shirts Acid Wash Loose Fit Vintage Washed Tee Shirt Short Sleeve Streetwear",
            description = "【Material】Mens Oversized Vintage T-Shirts are made of 100% pure cotton.\n【Fit】Oversized loose fit, drop shoulder.",
            price = 286638m,
            currency = "VND",
            images = new[]
            {
                "https://m.media-amazon.com/images/I/81LFSwiSXiL.jpg",
                "https://m.media-amazon.com/images/I/41+08UUw0JL.jpg",
                "https://m.media-amazon.com/images/I/415rbNcTBqL.jpg",
                "https://m.media-amazon.com/images/I/41C6DrojBnL.jpg",
                "https://m.media-amazon.com/images/I/51AfFisNDEL.jpg",
                "https://m.media-amazon.com/images/I/41LJBewMjqL.jpg",
                "https://m.media-amazon.com/images/I/51XYsFfu4UL.jpg"
            },
            variants = new[]
            {
                new { name = "Color", values = new[] { "Black", "Black+ivory", "Light Gray+ivory" } },
                new { name = "Size", values = new[] { "Small", "Medium", "Large", "X-Large", "XX-Large" } }
            },
            itemSpecifics = new Dictionary<string, string>
            {
                ["Department"] = "mens",
                ["Date First Available"] = "May 10, 2024",
                ["ASIN"] = "B0D3VRD52M",
                ["Fabric type"] = "100% Cotton",
                ["Care instructions"] = "Machine Wash",
                ["Origin"] = "Imported",
                ["Closure type"] = "Pull On"
            },
            raw = new { url = "https://www.amazon.com/dp/B0D3VHRVDC", host = "www.amazon.com", extractorVersion = "0.9.1", capturedAt = "2026-09-06T09:00:00.000Z" },
            channel = "Pod",
            podKind = "TShirt2D"
        };
        var dropship = new
        {
            source = "Zoro",
            sourceProductId = "G512176320",
            sourceUrl = "https://www.zoro.com/wokin-16-oz-claw-hammer-251216/i/G512176320/",
            title = "16 Oz Claw Hammer",
            description = "Wokin 16 Ounce Claw Hammer is a reliable and durable hammer. The hammerhead is drop forged.",
            price = 12.98m,
            currency = "USD",
            images = new[] { "https://www.zoro.com/static/cms/product/full/Wood%20Sales%20Inc_251208xx655eb805xx45d0xx4ec5xx9331xx53f21439af85xx06d5cf.jpeg" },
            itemSpecifics = new Dictionary<string, string>
            {
                ["Brand"] = "Wokin",
                ["MPN"] = "251216",
                ["SKU nguồn"] = "G512176320",
                ["MFR #"] = "251216",
                ["Zoro #"] = "G512176320",
                ["Country of Origin"] = "China"
            },
            raw = new { url = "https://www.zoro.com/wokin-16-oz-claw-hammer-251216/i/G512176320/", host = "www.zoro.com", extractorVersion = "0.9.1", capturedAt = "2026-09-06T09:05:00.000Z" },
            channel = "Dropship",
            podKind = (string?)null
        };

        var podResponse = await client.PostAsJsonAsync("/api/source-products/import", pod);
        var dropshipResponse = await client.PostAsJsonAsync("/api/source-products/import", dropship);
        Assert.Equal(HttpStatusCode.OK, podResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, dropshipResponse.StatusCode);
        var podCreated = await podResponse.Content.ReadFromJsonAsync<JsonElement>(Json);
        var dropshipCreated = await dropshipResponse.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Equal("created", podCreated.GetProperty("result").GetString());
        Assert.Equal("Pod", podCreated.GetProperty("channel").GetString());
        Assert.Equal("Dropship", dropshipCreated.GetProperty("channel").GetString());
        Assert.Equal("Processing", podCreated.GetProperty("enrichmentStatus").GetString());
        Assert.Equal("Processing", dropshipCreated.GetProperty("enrichmentStatus").GetString());
        var podSnapshotId = podCreated.GetProperty("sourceProductId").GetGuid();
        var dropshipSnapshotId = dropshipCreated.GetProperty("sourceProductId").GetGuid();
        var podProductId = podCreated.GetProperty("productId").GetGuid();
        var dropshipProductId = dropshipCreated.GetProperty("productId").GetGuid();

        client.DefaultRequestHeaders.Remove("X-Api-Key");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Snapshot vào đúng kho, giữ nguyên giá/tiền tệ/ảnh/thuộc tính/biến thể.
        var podSnapshot = await client.GetFromJsonAsync<JsonElement>($"/api/source-products/{podSnapshotId}");
        Assert.Equal("Pod", podSnapshot.GetProperty("channel").GetString());
        Assert.Equal("TShirt2D", podSnapshot.GetProperty("podKind").GetString());
        Assert.Equal("Amazon", podSnapshot.GetProperty("source").GetString());
        Assert.Equal(pod.sourceUrl, podSnapshot.GetProperty("sourceUrl").GetString());
        Assert.Equal("VND", podSnapshot.GetProperty("currency").GetString());
        Assert.Equal(286638m, podSnapshot.GetProperty("price").GetDecimal());
        Assert.Equal(7, podSnapshot.GetProperty("imageCount").GetInt32());
        Assert.True(podSnapshot.GetProperty("hasVariants").GetBoolean());
        Assert.Equal(2, podSnapshot.GetProperty("variants").GetArrayLength());
        Assert.Equal("100% Cotton", podSnapshot.GetProperty("itemSpecifics").GetProperty("Fabric type").GetString());
        Assert.Equal(podProductId, podSnapshot.GetProperty("productId").GetGuid());
        Assert.NotEqual(Guid.Empty, podSnapshot.GetProperty("importedByUserId").GetGuid());

        var dropshipSnapshot = await client.GetFromJsonAsync<JsonElement>($"/api/source-products/{dropshipSnapshotId}");
        Assert.Equal("Dropship", dropshipSnapshot.GetProperty("channel").GetString());
        Assert.Equal("None", dropshipSnapshot.GetProperty("podKind").GetString());
        Assert.Equal("Zoro", dropshipSnapshot.GetProperty("source").GetString());
        Assert.Equal("USD", dropshipSnapshot.GetProperty("currency").GetString());
        Assert.Equal(12.98m, dropshipSnapshot.GetProperty("price").GetDecimal());
        Assert.False(dropshipSnapshot.GetProperty("hasVariants").GetBoolean());
        Assert.Equal("Wokin", dropshipSnapshot.GetProperty("itemSpecifics").GetProperty("Brand").GetString());

        // Lịch sử crawl lọc theo kho: POD chỉ thấy snapshot POD và ngược lại.
        var podList = await client.GetFromJsonAsync<JsonElement>("/api/source-products?channel=Pod");
        var dropshipList = await client.GetFromJsonAsync<JsonElement>("/api/source-products?channel=Dropship");
        Assert.Contains(podList.EnumerateArray(), row => row.GetProperty("id").GetGuid() == podSnapshotId);
        Assert.DoesNotContain(podList.EnumerateArray(), row => row.GetProperty("id").GetGuid() == dropshipSnapshotId);
        Assert.Contains(dropshipList.EnumerateArray(), row => row.GetProperty("id").GetGuid() == dropshipSnapshotId);
        Assert.DoesNotContain(dropshipList.EnumerateArray(), row => row.GetProperty("id").GetGuid() == podSnapshotId);

        // Product nháp: Draft, ảnh/AI đang chờ, thuộc tính crawl đã thành aspects, chưa có shop/listing.
        foreach (var (productId, source, aspectName) in new[] { (podProductId, "Amazon", "Fabric type"), (dropshipProductId, "Zoro", "Brand") })
        {
            var product = await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}");
            Assert.Equal("Draft", product.GetProperty("status").GetString());
            Assert.Equal("Processing", product.GetProperty("enrichmentStatus").GetString());
            Assert.Equal("Pending", product.GetProperty("imageProcessingStatus").GetString());
            Assert.Equal("Pending", product.GetProperty("aiProcessingStatus").GetString());
            Assert.Equal(source, product.GetProperty("source").GetString());
            Assert.Contains(product.GetProperty("aspects").EnumerateArray(), row => row.GetProperty("name").GetString() == aspectName);
        }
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
            var created = await client.PostAsJsonAsync("/api/teams", new { name = $"Import {Guid.NewGuid():N}"[..18] });
            created.EnsureSuccessStatusCode();
            teamId = (await created.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("id").GetGuid();
        }
        else
        {
            teamId = teams[0].GetProperty("id").GetGuid();
        }

        var keyResponse = await client.PostAsJsonAsync("/api/api-keys", new { teamId, name = "test" });
        keyResponse.EnsureSuccessStatusCode();
        var keyBody = await keyResponse.Content.ReadFromJsonAsync<JsonElement>(Json);
        return (client, keyBody.GetProperty("apiKey").GetString()!, token);
    }

    private static ImportPayload ValidImport() => new(
        "Walmart",
        "123456789",
        "https://www.walmart.com/ip/test/123456789",
        "Stainless Mixing Bowl",
        "A kitchen bowl",
        12.99m,
        "USD",
        ["https://i5.walmartimages.com/asr/bowl.jpg"]);

    private sealed record ImportPayload(
        string Source,
        string SourceProductId,
        string SourceUrl,
        string Title,
        string Description,
        decimal Price,
        string Currency,
        string[] Images);
}

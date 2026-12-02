using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Features.AiStudio;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace EbayManager.Api.Tests;

/// <summary>AI Studio AI2: thư viện template dùng chung, thư viện ảnh, ảnh sản phẩm cắt viền, gắn / bỏ mockup ảnh chính (ảnh lưu VPS /media).</summary>
public class MockupApiTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public MockupApiTests(CustomWebAppFactory factory) => _factory = factory;

    private static object Design(params object[] extra) => new
    {
        version = 1,
        background = "#FFFFFF",
        layers = new object[] { new { id = "product", type = "product", x = 100, y = 100, width = 1400, height = 1400 } }.Concat(extra).ToArray()
    };

    private static byte[] Png(int width, int height, Action<Image<Rgba32>>? draw = null)
    {
        using var image = new Image<Rgba32>(width, height, Color.White);
        draw?.Invoke(image);
        using var output = new MemoryStream();
        image.Save(output, new PngEncoder());
        return output.ToArray();
    }

    private static void FillRect(Image<Rgba32> image, int x, int y, int width, int height)
    {
        for (var row = y; row < y + height; row++)
        for (var col = x; col < x + width; col++) image[col, row] = new Rgba32(220, 30, 40);
    }

    private static byte[] Jpeg(int width, int height)
    {
        using var image = new Image<Rgba32>(width, height, Color.White);
        using var output = new MemoryStream();
        image.Save(output, new JpegEncoder());
        return output.ToArray();
    }

    [Fact]
    public async Task Built_in_templates_are_seeded_once_and_only_copies_can_be_edited()
    {
        var (client, _, _, _) = await TestAuth.SeedListingContextAsync(_factory);
        await SeedTemplatesAsync();
        await SeedTemplatesAsync();

        var templates = await client.GetFromJsonAsync<JsonElement>("/api/mockup/templates", TestAuth.Json);
        var builtIns = templates.EnumerateArray().Where(t => t.GetProperty("isBuiltIn").GetBoolean()).ToList();
        Assert.Equal(MockupSeed.BuiltIns.Count, builtIns.Count);
        Assert.Single(templates.EnumerateArray(), t => t.GetProperty("isDefault").GetBoolean());
        var plain = builtIns.Single(t => t.GetProperty("name").GetString() == "Trắng trơn");
        Assert.False(plain.GetProperty("hasOverlay").GetBoolean());
        Assert.False(plain.GetProperty("canEdit").GetBoolean());
        var id = plain.GetProperty("id").GetGuid();

        var edit = await client.PutAsJsonAsync($"/api/mockup/templates/{id}", new { name = "x", design = Design() });
        Assert.Equal(HttpStatusCode.Forbidden, edit.StatusCode);

        var copy = await (await client.PostAsync($"/api/mockup/templates/{id}/duplicate", null)).Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json);
        Assert.True(copy.GetProperty("canEdit").GetBoolean());
        var copyId = copy.GetProperty("id").GetGuid();
        var thumbnail = "data:image/png;base64," + Convert.ToBase64String(Png(400, 400));
        var badge = new { id = "badge", type = "text", x = 60, y = 60, width = 500, height = 120, text = "FREE SHIPPING", fontFamily = "Montserrat", fontSize = 56, fontWeight = 800, fill = "#FFFFFF", background = "#D7263D", radius = 60, padding = 20 };
        var saved = await client.PutAsJsonAsync($"/api/mockup/templates/{copyId}", new { name = "Shop badge", tags = "badge, đỏ, badge", design = Design(badge), thumbnail });
        saved.EnsureSuccessStatusCode();
        var body = await saved.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json);
        Assert.True(body.GetProperty("hasOverlay").GetBoolean());
        Assert.Equal("badge, đỏ", body.GetProperty("tags").GetString());
        var thumbUrl = body.GetProperty("thumbnailUrl").GetString()!;
        Assert.StartsWith("/media/templates/", thumbUrl);
        Assert.True(File.Exists(Path.Combine(_factory.MediaRoot, thumbUrl["/media/".Length..])));
        var served = await client.GetAsync(thumbUrl);
        Assert.Equal(("image/jpeg", "nosniff"), (served.Content.Headers.ContentType?.MediaType, served.Headers.GetValues("X-Content-Type-Options").Single()));

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/mockup/templates/{copyId}")).StatusCode);
        var after = await client.GetFromJsonAsync<JsonElement>("/api/mockup/templates", TestAuth.Json);
        Assert.DoesNotContain(after.EnumerateArray(), t => t.GetProperty("id").GetGuid() == copyId);
    }

    [Fact]
    public async Task Designs_are_validated_on_the_server()
    {
        var (client, _, _, _) = await TestAuth.SeedListingContextAsync(_factory);
        async Task<HttpStatusCode> Create(object design) => (await client.PostAsJsonAsync("/api/mockup/templates", new { name = "t", design })).StatusCode;

        Assert.Equal(HttpStatusCode.OK, await Create(Design()));
        Assert.Equal(HttpStatusCode.BadRequest, await Create(new { version = 1, background = "#FFFFFF", layers = Array.Empty<object>() }));
        Assert.Equal(HttpStatusCode.BadRequest, await Create(Design(new { id = "p2", type = "product", x = 0, y = 0, width = 10, height = 10 })));
        Assert.Equal(HttpStatusCode.BadRequest, await Create(Design(new { id = "t", type = "text", x = 0, y = 0, width = 10, height = 10, text = "Hi", fontFamily = "Comic Sans", fontSize = 40, fontWeight = 700 })));
        Assert.Equal(HttpStatusCode.BadRequest, await Create(Design(new { id = "s", type = "shape", shape = "rect", x = 0, y = 0, width = 10, height = 10, fill = "red" })));
        Assert.Equal(HttpStatusCode.BadRequest, await Create(Design(new { id = "i", type = "image", x = 0, y = 0, width = 10, height = 10, src = "https://evil.example/x.png" })));
        Assert.Equal(HttpStatusCode.NotFound, await Create(Design(new { id = "i", type = "image", x = 0, y = 0, width = 10, height = 10, src = "/media/assets/abc.png" })));
    }

    [Fact]
    public async Task Assets_are_reencoded_png_in_the_shared_library()
    {
        var (client, _, _, _) = await TestAuth.SeedListingContextAsync(_factory);
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(Png(1600, 1600, img => FillRect(img, 0, 0, 200, 200)));
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(file, "file", "canva-frame.png");

        var response = await client.PostAsync("/api/mockup/assets", form);

        response.EnsureSuccessStatusCode();
        var asset = await response.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json);
        Assert.Equal(("canva-frame", 1600, 1600), (asset.GetProperty("name").GetString(), asset.GetProperty("width").GetInt32(), asset.GetProperty("height").GetInt32()));
        Assert.StartsWith("/media/assets/", asset.GetProperty("url").GetString());
        Assert.Contains((await client.GetFromJsonAsync<JsonElement>("/api/mockup/assets", TestAuth.Json)).EnumerateArray(),
            a => a.GetProperty("id").GetGuid() == asset.GetProperty("id").GetGuid());

        var url = asset.GetProperty("url").GetString()!;
        var team = (await client.GetFromJsonAsync<JsonElement>("/api/teams"))[0].GetProperty("id").GetGuid();
        async Task<HttpClient> Seller()
        {
            var email = $"{Guid.NewGuid():N}@test.local";
            const string password = "SellerTest12345!";
            (await client.PostAsJsonAsync("/api/users", new { email, password, displayName = "Seller", role = "Employee", teamId = team })).EnsureSuccessStatusCode();
            var seller = _factory.CreateClient();
            seller.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await TestAuth.LoginAsync(seller, email, password));
            return seller;
        }
        using var first = await Seller();
        using var second = await Seller();
        using var sellerForm = new MultipartFormDataContent { { new ByteArrayContent(Png(20, 20)), "file", "own.png" } };
        var own = await (await first.PostAsync("/api/mockup/assets", sellerForm)).Content.ReadFromJsonAsync<JsonElement>();
        var ownUrl = own.GetProperty("url").GetString()!;
        Assert.Equal(HttpStatusCode.OK, (await first.GetAsync(ownUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(ownUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await second.GetAsync(ownUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await first.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _factory.CreateClient().GetAsync(ownUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await second.PostAsJsonAsync("/api/mockup/templates", new
            { name = "Private asset", design = Design(new { id = "i", type = "image", x = 0, y = 0, width = 10, height = 10, src = ownUrl }) })).StatusCode);
        first.DefaultRequestHeaders.Authorization = null;
        Assert.Equal(HttpStatusCode.OK, (await first.GetAsync(ownUrl)).StatusCode);
        (await first.PostAsync("/api/auth/logout", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await first.GetAsync(ownUrl)).StatusCode);

        using var bad = new MultipartFormDataContent { { new ByteArrayContent("not an image"u8.ToArray()), "file", "x.png" } };
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/api/mockup/assets", bad)).StatusCode);
    }

    [Fact]
    public async Task Cutout_trims_the_white_border_and_reports_a_white_background()
    {
        var (client, _, productId, _) = await TestAuth.SeedListingContextAsync(_factory);
        Guid imageId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var image = await db.ProductImages.FirstAsync(i => i.ProductId == productId);
            imageId = image.Id;
            _factory.FakeImages.Images[image.Url] = Png(800, 600, img => FillRect(img, 300, 200, 200, 100));
        }

        var response = await client.GetAsync($"/api/ai-studio/products/{productId}/images/{imageId}/cutout");

        response.EnsureSuccessStatusCode();
        Assert.Equal("1", response.Headers.GetValues("X-White-Background").Single());
        using var cut = Image.Load<Rgba32>(await response.Content.ReadAsByteArrayAsync());
        Assert.Equal((208, 108), (cut.Width, cut.Height)); // 200×100 + lề 4 px mỗi bên
    }

    [Fact]
    public async Task Mockup_becomes_the_main_photo_keeps_the_originals_and_can_be_removed()
    {
        var (client, _, productId, _) = await TestAuth.SeedListingContextAsync(_factory);
        Guid originalId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            originalId = (await scope.ServiceProvider.GetRequiredService<AppDbContext>().ProductImages.FirstAsync(i => i.ProductId == productId)).Id;
        }

        async Task<HttpResponseMessage> Apply(byte[] jpeg)
        {
            using var form = new MultipartFormDataContent();
            var file = new ByteArrayContent(jpeg);
            file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
            form.Add(file, "file", "mockup.jpg");
            form.Add(new StringContent(originalId.ToString()), "sourceImageId");
            return await client.PostAsync($"/api/ai-studio/products/{productId}/mockup", form);
        }

        Assert.Equal(HttpStatusCode.BadRequest, (await Apply(Jpeg(1000, 1000))).StatusCode); // phải đúng 1600×1600
        var first = await (await Apply(Jpeg(1600, 1600))).Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json);
        var firstUrl = first.GetProperty("url").GetString()!;
        Assert.StartsWith("http://localhost/media/mockups/", firstUrl);
        var second = await (await Apply(Jpeg(1600, 1600))).Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json);
        Assert.Equal(["https://example.com/widget.jpg"], second.GetProperty("images").EnumerateArray().Skip(1).Select(i => i.GetString()).ToArray());
        Assert.False(File.Exists(Path.Combine(_factory.MediaRoot, new Uri(firstUrl).AbsolutePath["/media/".Length..]))); // thay mockup cũ → xóa tệp cũ

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var images = await scope.ServiceProvider.GetRequiredService<AppDbContext>().ProductImages.AsNoTracking()
                .Where(i => i.ProductId == productId).OrderBy(i => i.SortOrder).ToListAsync();
            Assert.Equal((2, MockupService.ProcessingMockup, "https://example.com/widget.jpg"), (images.Count, images[0].Processing, images[0].OriginalUrl));
            Assert.Equal((originalId, 1), (images[1].Id, images[1].SortOrder));
            Assert.True(EbayManager.Api.Features.Products.ImageProcessingService.IsHosted(images[0])); // eBay đăng được
        }

        var removed = await client.DeleteAsync($"/api/ai-studio/products/{productId}/mockup");
        Assert.Equal(["https://example.com/widget.jpg"], (await removed.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json)).EnumerateArray().Select(i => i.GetString()).ToArray());
    }

    [Fact]
    public void Media_paths_accept_only_app_generated_names()
    {
        Assert.Equal("assets/abc.png", EbayManager.Api.Integrations.Media.FileMediaStore.RelativeFromUrl("/media/assets/abc.png"));
        Assert.Equal("mockups/2026/10/a1.jpg", EbayManager.Api.Integrations.Media.FileMediaStore.RelativeFromUrl("https://manusops.com/media/mockups/2026/10/a1.jpg", ["manusops.com"]));
        foreach (var bad in new[] { "/media/../keys/x.png", "/media//dev/zero", "/media/assets/a.png/../../x.png", "/media/assets/a.svg", "https://evil.example/media/assets/a.png",
                     "/media/assets\\a.png", "/media/a.png", "media/assets/a.png" })
        {
            Assert.Null(EbayManager.Api.Integrations.Media.FileMediaStore.RelativeFromUrl(bad));
        }

        Assert.Null(EbayManager.Api.Integrations.Media.FileMediaStore.RelativeFromUrl("https://example.com/media//dev/zero", ["example.com"]));
    }

    [Fact]
    public async Task Cutout_never_reads_local_files_for_user_supplied_urls()
    {
        var (client, _, productId, _) = await TestAuth.SeedListingContextAsync(_factory);
        const string sneaky = "https://example.com/media/templates/x.jpg";
        Guid imageId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var image = await db.ProductImages.FirstAsync(i => i.ProductId == productId);
            image.Url = sneaky;
            await db.SaveChangesAsync();
            imageId = image.Id;
        }

        Directory.CreateDirectory(Path.Combine(_factory.MediaRoot, "templates"));
        await File.WriteAllBytesAsync(Path.Combine(_factory.MediaRoot, "templates", "x.jpg"), Jpeg(10, 10));
        _factory.FakeImages.Images[sneaky] = Png(100, 100);

        (await client.GetAsync($"/api/ai-studio/products/{productId}/images/{imageId}/cutout")).EnsureSuccessStatusCode();

        Assert.Contains(sneaky, _factory.FakeImages.Downloaded); // tải qua ImageDownloader (chống SSRF), không đọc tệp trên đĩa
    }

    [Fact]
    public async Task Listings_with_a_pinned_image_order_get_the_mockup_first_and_lose_replaced_ones()
    {
        var (client, _, productId, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var listingId = await TestAuth.CreateDraftAsync(client, productId, accountId);
        Guid originalId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            originalId = (await db.ProductImages.FirstAsync(i => i.ProductId == productId)).Id;
            (await db.Listings.FirstAsync(l => l.Id == listingId)).ImageOrderJson = JsonSerializer.Serialize(new[] { originalId });
            await db.SaveChangesAsync();
        }

        async Task<Guid> Apply()
        {
            using var form = new MultipartFormDataContent();
            var file = new ByteArrayContent(Jpeg(1600, 1600));
            file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
            form.Add(file, "file", "mockup.jpg");
            var response = await client.PostAsync($"/api/ai-studio/products/{productId}/mockup", form);
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json)).GetProperty("imageId").GetGuid();
        }

        async Task<Guid[]> Order()
        {
            await using var scope = _factory.Services.CreateAsyncScope();
            var json = (await scope.ServiceProvider.GetRequiredService<AppDbContext>().Listings.AsNoTracking().FirstAsync(l => l.Id == listingId)).ImageOrderJson!;
            return JsonSerializer.Deserialize<Guid[]>(json)!;
        }

        var first = await Apply();
        Assert.Equal([first, originalId], await Order());
        var second = await Apply();
        Assert.Equal([second, originalId], await Order());
        (await client.DeleteAsync($"/api/ai-studio/products/{productId}/mockup")).EnsureSuccessStatusCode();
        Assert.Equal([originalId], await Order());
    }

    private async Task SeedTemplatesAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await MockupSeed.EnsureAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>(), CancellationToken.None);
    }
}

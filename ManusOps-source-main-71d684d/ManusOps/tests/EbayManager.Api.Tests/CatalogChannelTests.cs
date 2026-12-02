using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

public class CatalogChannelTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;
    private static readonly JsonSerializerOptions Json = TestAuth.Json;

    public CatalogChannelTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Import_and_list_are_isolated_by_channel()
    {
        var (client, apiKey, token) = await ReadyKeyAsync();
        client.DefaultRequestHeaders.Remove("Authorization");
        client.DefaultRequestHeaders.Add("X-Api-Key", apiKey);
        var id = $"ch-{Guid.NewGuid():N}";
        var dropship = await client.PostAsJsonAsync("/api/source-products/import", Payload(id, "Dropship"));
        dropship.EnsureSuccessStatusCode();
        var pod = await client.PostAsJsonAsync("/api/source-products/import", Payload(id, "Pod", "TShirt2D"));
        pod.EnsureSuccessStatusCode();

        client.DefaultRequestHeaders.Remove("X-Api-Key");
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        var dropshipList = await client.GetFromJsonAsync<JsonElement>("/api/source-products?channel=Dropship");
        var podList = await client.GetFromJsonAsync<JsonElement>("/api/source-products?channel=Pod");
        Assert.Contains(dropshipList.EnumerateArray(), row => row.GetProperty("sourceProductId").GetString() == id && row.GetProperty("channel").GetString() == "Dropship");
        Assert.Contains(podList.EnumerateArray(), row => row.GetProperty("sourceProductId").GetString() == id && row.GetProperty("podKind").GetString() == "TShirt2D");
        Assert.DoesNotContain(podList.EnumerateArray(), row => row.GetProperty("channel").GetString() == "Dropship" && row.GetProperty("sourceProductId").GetString() == id);
    }

    [Fact]
    public async Task Convert_copies_channel_and_pod_kind()
    {
        var (client, apiKey, token) = await ReadyKeyAsync();
        client.DefaultRequestHeaders.Remove("Authorization");
        client.DefaultRequestHeaders.Add("X-Api-Key", apiKey);
        var imported = await (await client.PostAsJsonAsync("/api/source-products/import", Payload($"pod-{Guid.NewGuid():N}", "Pod", "Poster")))
            .Content.ReadFromJsonAsync<JsonElement>(Json);
        var sourceId = imported.GetProperty("sourceProductId").GetGuid();

        client.DefaultRequestHeaders.Remove("X-Api-Key");
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        var converted = await client.PostAsJsonAsync($"/api/source-products/{sourceId}/convert", new { });
        converted.EnsureSuccessStatusCode();
        var productId = (await converted.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("productId").GetGuid();
        var product = await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}");
        Assert.Equal("Pod", product.GetProperty("channel").GetString());
        Assert.Equal("Poster", product.GetProperty("podKind").GetString());
    }

    [Fact]
    public async Task Seo_is_dropship_only_and_does_not_save()
    {
        var (client, _, productId, _) = await TestAuth.SeedListingContextAsync(_factory);
        var before = _factory.FakeAi.SeoCalls;
        var ok = await client.PostAsJsonAsync($"/api/products/{productId}/ai/seo", new { });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var body = await ok.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Equal("Đề xuất SEO — chưa lưu", body.GetProperty("label").GetString());
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("title").GetString()));
        Assert.True(_factory.FakeAi.SeoCalls > before);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var product = await db.Products.AsNoTracking().FirstAsync(p => p.Id == productId);
            Assert.Equal("Acme Steel Widget", product.Title);
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var product = await db.Products.FirstAsync(p => p.Id == productId);
            product.Channel = CatalogChannel.Pod;
            product.PodKind = PodKind.TShirt2D;
            await db.SaveChangesAsync();
        }

        var denied = await client.PostAsJsonAsync($"/api/products/{productId}/ai/seo", new { });
        Assert.Equal(HttpStatusCode.BadRequest, denied.StatusCode);
    }

    [Fact]
    public async Task Pod_template_applies_title_and_description_tokens()
    {
        var (client, teamId, productId, _) = await TestAuth.SeedListingContextAsync(_factory);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var row = await db.Products.FirstAsync(p => p.Id == productId);
            row.Channel = CatalogChannel.Pod;
            row.PodKind = PodKind.TShirt2D;
            row.Description = "Soft cotton tee.";
            await db.SaveChangesAsync();
        }

        var created = await client.PostAsJsonAsync("/api/listing-templates", new
        {
            teamId,
            channel = "Pod",
            podKind = "TShirt2D",
            name = "2D shirt default",
            titlePattern = "{{title}} {{kind}}",
            descriptionPattern = "POD {{kind}}\n{{description}}\nSKU {{sku}}",
            defaultCategoryId = "15724",
            aspects = new[] { new { name = "Style", value = "Graphic Tee" } }
        });
        created.EnsureSuccessStatusCode();
        var templateId = (await created.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("id").GetGuid();

        var applied = await client.PostAsJsonAsync($"/api/products/{productId}/apply-template", new { templateId });
        applied.EnsureSuccessStatusCode();
        var snapshot = await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}");
        Assert.Contains("2D T-Shirt", snapshot.GetProperty("title").GetString());
        Assert.Contains("Soft cotton tee.", snapshot.GetProperty("description").GetString());
        Assert.Equal(templateId, snapshot.GetProperty("listingTemplateId").GetGuid());
        Assert.Contains(snapshot.GetProperty("aspects").EnumerateArray(), a => a.GetProperty("name").GetString() == "Style");
    }

    private async Task<(HttpClient Client, string ApiKey, string Token)> ReadyKeyAsync()
    {
        var client = _factory.CreateClient();
        var token = await TestAuth.LoginAsync(client, CustomWebAppFactory.AdminEmail, CustomWebAppFactory.AdminPassword);
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        var teams = await client.GetFromJsonAsync<JsonElement>("/api/teams");
        var teamId = teams[0].GetProperty("id").GetGuid();
        var keyResponse = await client.PostAsJsonAsync("/api/api-keys", new { teamId, name = "channel-test" });
        keyResponse.EnsureSuccessStatusCode();
        var apiKey = (await keyResponse.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("apiKey").GetString()!;
        return (client, apiKey, token);
    }

    private static object Payload(string sourceProductId, string channel, string? podKind = null) => new
    {
        source = "Amazon",
        sourceProductId,
        sourceUrl = "https://www.amazon.com/dp/B0TESTTEE01",
        title = "Graphic Cotton Tee",
        description = "A cotton tee",
        price = 14.99m,
        currency = "USD",
        images = new[] { "https://m.media-amazon.com/images/I/tee.jpg" },
        channel,
        podKind
    };
}

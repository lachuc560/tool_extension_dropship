using System.Net.Http.Json;
using System.Text.Json;

namespace EbayManager.Api.Tests;

public class ListingTemplateManageTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;
    private static readonly JsonSerializerOptions Json = TestAuth.Json;

    public ListingTemplateManageTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Update_deactivate_and_reactivate_template()
    {
        var (client, teamId, _, _) = await TestAuth.SeedListingContextAsync(_factory);

        var created = await client.PostAsJsonAsync("/api/listing-templates", new
        {
            teamId,
            channel = "Pod",
            podKind = "Poster",
            name = "Poster gốc",
            titlePattern = "{{title}} {{kind}}",
            descriptionPattern = "{{description}}",
            defaultCategoryId = "158966",
            aspects = new[] { new { name = "Type", value = "Poster" } }
        });
        created.EnsureSuccessStatusCode();
        var templateId = (await created.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("id").GetGuid();

        var updated = await client.PutAsJsonAsync($"/api/listing-templates/{templateId}", new
        {
            teamId,
            channel = "Pod",
            podKind = "Poster",
            name = "Poster đã sửa",
            titlePattern = "{{title}} {{kind}} {{sku}}",
            descriptionPattern = "{{description}}\nSKU {{sku}}",
            defaultCategoryId = "158966",
            aspects = new[] { new { name = "Type", value = "Art Poster" } },
            isActive = false
        });
        updated.EnsureSuccessStatusCode();
        var body = await updated.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Equal("Poster đã sửa", body.GetProperty("name").GetString());
        Assert.Equal("{{title}} {{kind}} {{sku}}", body.GetProperty("titlePattern").GetString());
        Assert.False(body.GetProperty("isActive").GetBoolean());
        Assert.Contains(body.GetProperty("aspects").EnumerateArray(), a => a.GetProperty("value").GetString() == "Art Poster");

        var activeOnly = await client.GetFromJsonAsync<JsonElement>("/api/listing-templates?channel=Pod");
        Assert.DoesNotContain(activeOnly.EnumerateArray(), row => row.GetProperty("id").GetGuid() == templateId);

        var all = await client.GetFromJsonAsync<JsonElement>("/api/listing-templates?channel=Pod&includeInactive=true");
        Assert.Contains(all.EnumerateArray(), row => row.GetProperty("id").GetGuid() == templateId && !row.GetProperty("isActive").GetBoolean());

        var reactivated = await client.PutAsJsonAsync($"/api/listing-templates/{templateId}", new
        {
            teamId,
            channel = "Pod",
            podKind = "Poster",
            name = "Poster đã sửa",
            titlePattern = "{{title}} {{kind}} {{sku}}",
            descriptionPattern = "{{description}}",
            aspects = Array.Empty<object>(),
            isActive = true
        });
        reactivated.EnsureSuccessStatusCode();
        var visibleAgain = await client.GetFromJsonAsync<JsonElement>("/api/listing-templates?channel=Pod");
        Assert.Contains(visibleAgain.EnumerateArray(), row => row.GetProperty("id").GetGuid() == templateId);
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

/// <summary>Màn duyệt listing: kiểm tra nhiều listing một lượt, đăng hàng loạt, template cho Dropship.</summary>
public class ListingBulkPublishTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public ListingBulkPublishTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    private static async Task<Guid> CreateIncompleteDraftAsync(HttpClient client, Guid productId, Guid accountId)
    {
        var create = await client.PostAsJsonAsync("/api/listings", new
        {
            productId,
            ebayAccountId = accountId,
            marketplaceId = "EBAY_US",
            categoryId = "",
            sku = $"INC{Guid.NewGuid():N}"[..14],
            quantity = 1,
            price = 10,
            currency = "USD",
            itemLocation = "",
            fulfillmentPolicyId = "",
            paymentPolicyId = "",
            returnPolicyId = ""
        });
        create.EnsureSuccessStatusCode();
        return (await create.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json)).GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task Check_reports_ready_and_missing_fields_per_listing()
    {
        var (client, _, productId, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var ready = await TestAuth.CreateDraftAsync(client, productId, accountId);
        var incomplete = await CreateIncompleteDraftAsync(client, productId, accountId);

        var response = await client.PostAsJsonAsync("/api/listings/check", new { listingIds = new[] { ready, incomplete } });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json);

        Assert.Equal(1, body.GetProperty("ready").GetInt32());
        Assert.Equal(1, body.GetProperty("notReady").GetInt32());
        var items = body.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(ready, items[0].GetProperty("listingId").GetGuid());
        Assert.True(items[0].GetProperty("ready").GetBoolean());
        Assert.False(items[1].GetProperty("ready").GetBoolean());
        var errors = items[1].GetProperty("errors");
        Assert.True(errors.TryGetProperty("categoryId", out _));
        Assert.True(errors.TryGetProperty("itemLocation", out _));
        // Thiếu category thì không hỏi eBay nữa → không có lỗi aspects/policy nối tiếp gây nhiễu.
        Assert.False(errors.TryGetProperty("aspects", out _));
    }

    [Fact]
    public async Task Bulk_publish_queues_ready_listings_and_reports_the_rest_separately()
    {
        var (client, _, productId, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var ready = await TestAuth.CreateDraftAsync(client, productId, accountId);
        var incomplete = await CreateIncompleteDraftAsync(client, productId, accountId);
        var published = await TestAuth.CreateDraftAsync(client, productId, accountId, $"PUB{Guid.NewGuid():N}"[..14]);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var listing = await db.Listings.FirstAsync(l => l.Id == published);
            listing.Status = ListingStatus.Published;
            listing.EbayOfferId = "offer-existing";
            await db.SaveChangesAsync();
        }

        var response = await client.PostAsJsonAsync("/api/listings/bulk-publish", new { listingIds = new[] { ready, incomplete, published } });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json);

        Assert.Equal(1, body.GetProperty("queued").GetInt32());
        Assert.Equal(1, body.GetProperty("failed").GetInt32());
        Assert.Equal(1, body.GetProperty("skipped").GetInt32());
        var items = body.GetProperty("items").EnumerateArray().ToDictionary(item => item.GetProperty("listingId").GetGuid());
        Assert.Equal("Queued", items[ready].GetProperty("outcome").GetString());
        Assert.Equal("Error", items[incomplete].GetProperty("outcome").GetString());
        Assert.True(items[incomplete].GetProperty("errors").TryGetProperty("categoryId", out _));
        Assert.Equal("Skipped", items[published].GetProperty("outcome").GetString());

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(ListingStatus.Queued, (await db.Listings.FirstAsync(l => l.Id == ready)).Status);
            Assert.Equal(ListingStatus.Draft, (await db.Listings.FirstAsync(l => l.Id == incomplete)).Status);
        }

        await TestAuth.RunPublishJobAsync(_factory, ready);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(ListingStatus.Published, (await db.Listings.FirstAsync(l => l.Id == ready)).Status);
        }
    }

    [Fact]
    public async Task Check_rejects_a_parent_category_and_an_unknown_category_before_asking_for_aspects()
    {
        var (client, _, productId, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var parent = await TestAuth.CreateDraftAsync(client, productId, accountId, $"PAR{Guid.NewGuid():N}"[..14]);
        var unknown = await TestAuth.CreateDraftAsync(client, productId, accountId, $"UNK{Guid.NewGuid():N}"[..14]);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            (await db.Listings.FirstAsync(l => l.Id == parent)).CategoryId = "9999";
            (await db.Listings.FirstAsync(l => l.Id == unknown)).CategoryId = "0000";
            await db.SaveChangesAsync();
        }

        var response = await client.PostAsJsonAsync("/api/listings/check", new { listingIds = new[] { parent, unknown } });
        response.EnsureSuccessStatusCode();
        var items = (await response.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json)).GetProperty("items").EnumerateArray().ToList();
        Assert.Contains("danh mục cha", items[0].GetProperty("errors").GetProperty("categoryId")[0].GetString());
        Assert.Contains("không có trên eBay", items[1].GetProperty("errors").GetProperty("categoryId")[0].GetString());
        Assert.False(items[0].GetProperty("errors").TryGetProperty("aspects", out _));
    }

    [Fact]
    public async Task Category_suggestions_come_from_the_store_token_and_need_three_characters()
    {
        var (client, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var ok = await client.GetFromJsonAsync<JsonElement>($"/api/ebay-accounts/{accountId}/category-suggestions?q=side%20mirror%20camry", TestAuth.Json);
        var first = ok.EnumerateArray().First();
        Assert.Equal("33559", first.GetProperty("categoryId").GetString());
        Assert.Contains("Mirror Assemblies", first.GetProperty("path").GetString());
        Assert.True(first.GetProperty("leaf").GetBoolean());

        var tooShort = await client.GetAsync($"/api/ebay-accounts/{accountId}/category-suggestions?q=ab");
        Assert.Equal(HttpStatusCode.BadRequest, tooShort.StatusCode);
    }

    [Fact]
    public async Task Bulk_publish_rejects_empty_selection()
    {
        var (client, _, _, _) = await TestAuth.SeedListingContextAsync(_factory);
        var response = await client.PostAsJsonAsync("/api/listings/bulk-publish", new { listingIds = Array.Empty<Guid>() });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Dropship_template_applies_category_and_aspects_to_a_dropship_product()
    {
        var (client, teamId, productId, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var create = await client.PostAsJsonAsync("/api/listing-templates", new
        {
            teamId,
            channel = "Dropship",
            podKind = "None",
            name = "Phụ tùng ô tô mặc định",
            titlePattern = "{{title}}",
            descriptionPattern = "{{description}}",
            marketplaceId = "EBAY_US",
            defaultCategoryId = "33559",
            aspects = new[] { new { name = "Type", value = "Mirror" }, new { name = "Warranty", value = "1 Year" } },
            isActive = true
        });
        Assert.Equal(HttpStatusCode.OK, create.StatusCode);
        var templateId = (await create.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json)).GetProperty("id").GetGuid();

        var apply = await client.PostAsJsonAsync($"/api/products/{productId}/apply-template", new { templateId });
        apply.EnsureSuccessStatusCode();
        var product = await apply.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json);
        Assert.Equal(templateId, product.GetProperty("listingTemplateId").GetGuid());
        var aspects = product.GetProperty("aspects").EnumerateArray()
            .ToDictionary(a => a.GetProperty("name").GetString()!, a => a.GetProperty("value").GetString());
        Assert.Equal("1 Year", aspects["Warranty"]);

        // Tạo nháp không ghi category → lấy category mặc định của template.
        var listing = await client.PostAsJsonAsync("/api/listings", new
        {
            productId,
            ebayAccountId = accountId,
            marketplaceId = "EBAY_US",
            categoryId = "",
            sku = $"TPL{Guid.NewGuid():N}"[..14],
            quantity = 1,
            price = 25,
            currency = "USD",
            itemLocation = "Austin, TX",
            merchantLocationKey = "default",
            fulfillmentPolicyId = "ful-1",
            paymentPolicyId = "pay-1",
            returnPolicyId = "ret-1"
        });
        listing.EnsureSuccessStatusCode();
        Assert.Equal("33559", (await listing.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json)).GetProperty("categoryId").GetString());
    }

    [Fact]
    public async Task Delete_removes_draft_and_failed_listings_but_rejects_published_listing()
    {
        var (client, _, productId, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var sku = $"DEL{Guid.NewGuid():N}"[..14];
        var draftId = await TestAuth.CreateDraftAsync(client, productId, accountId, sku);
        var failedId = await TestAuth.CreateDraftAsync(client, productId, accountId, $"FLD{Guid.NewGuid():N}"[..14]);
        var publishedId = await TestAuth.CreateDraftAsync(client, productId, accountId, $"PUB{Guid.NewGuid():N}"[..14]);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var failed = await db.Listings.FirstAsync(l => l.Id == failedId);
            failed.Status = ListingStatus.Failed;
            failed.LastError = "eBay rejected";
            var published = await db.Listings.FirstAsync(l => l.Id == publishedId);
            published.Status = ListingStatus.Published;
            published.EbayListingId = "110599999999";
            await db.SaveChangesAsync();
        }

        var delDraft = await client.DeleteAsync($"/api/listings/{draftId}");
        Assert.Equal(HttpStatusCode.NoContent, delDraft.StatusCode);

        var delFailed = await client.DeleteAsync($"/api/listings/{failedId}");
        Assert.Equal(HttpStatusCode.NoContent, delFailed.StatusCode);

        var delPublished = await client.DeleteAsync($"/api/listings/{publishedId}");
        Assert.Equal(HttpStatusCode.Conflict, delPublished.StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.False(await db.Listings.AnyAsync(l => l.Id == draftId));
            Assert.False(await db.Listings.AnyAsync(l => l.Id == failedId));
            Assert.True(await db.Listings.AnyAsync(l => l.Id == publishedId));
        }

        // Xóa nháp giải phóng SKU để tạo lại bản nháp mới trên cùng cửa hàng.
        var recreatedId = await TestAuth.CreateDraftAsync(client, productId, accountId, sku);
        Assert.NotEqual(Guid.Empty, recreatedId);
    }

    [Fact]
    public async Task Bulk_delete_removes_draft_and_failed_listings_and_skips_published()
    {
        var (client, _, productId, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var draftId = await TestAuth.CreateDraftAsync(client, productId, accountId, $"BD1{Guid.NewGuid():N}"[..14]);
        var failedId = await TestAuth.CreateDraftAsync(client, productId, accountId, $"BD2{Guid.NewGuid():N}"[..14]);
        var publishedId = await TestAuth.CreateDraftAsync(client, productId, accountId, $"BD3{Guid.NewGuid():N}"[..14]);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            (await db.Listings.FirstAsync(l => l.Id == failedId)).Status = ListingStatus.Failed;
            var published = await db.Listings.FirstAsync(l => l.Id == publishedId);
            published.Status = ListingStatus.Published;
            published.EbayListingId = "110599999998";
            await db.SaveChangesAsync();
        }

        var response = await client.PostAsJsonAsync("/api/listings/bulk-delete", new
        {
            listingIds = new[] { draftId, failedId, publishedId }
        });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json);
        Assert.Equal(2, body.GetProperty("deleted").GetInt32());
        Assert.Equal(1, body.GetProperty("skipped").GetInt32());

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.False(await db.Listings.AnyAsync(l => l.Id == draftId));
            Assert.False(await db.Listings.AnyAsync(l => l.Id == failedId));
            Assert.True(await db.Listings.AnyAsync(l => l.Id == publishedId));
        }
    }
}

using System.Net;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Hubs;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using System.Net.Http.Json;
using System.Net.Http.Headers;
using EbayManager.Api.Common.Text;
using EbayManager.Api.Integrations.Ai;
using EbayManager.Api.Integrations.Ebay;
using Microsoft.AspNetCore.Identity;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Listings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

public class ListingVariantTests
{
    [Fact]
    public void Similarity_is_word_set_jaccard()
    {
        Assert.Equal(100, EbayManager.Api.Common.Text.TextSimilarity.WordOverlapPercent("Acme Steel Widget", "Steel Widget Acme"));
        Assert.Equal(50, EbayManager.Api.Common.Text.TextSimilarity.WordOverlapPercent("Acme Steel Widget", "Steel Widget Blue"));
        Assert.Equal(100, EbayManager.Api.Common.Text.TextSimilarity.WordOverlapPercent("ACME, steel! widget a", "steel widget Acme"));
    }
    [Fact]
    public async Task Heuristic_is_deterministic_truthful_and_keeps_numbers()
    {
        var ai = new EbayManager.Api.Integrations.Ai.HeuristicAiTextClient();
        var ctx = new EbayManager.Api.Integrations.Ai.AiVariantContext { Title = "Acme Widget - Steel Black | Kitchen Tool", Description = "Contains 12 pieces. Length 5.25 cm. Capacity 100 ml.", AspectHints = ["Color=Blue", "Material=Aluminum", "Size=Large"], UsedTitles = ["Acme Widget - Steel Black | Kitchen Tool"], Seed = 1, StyleHint = "short" };
        var a = await ai.SuggestListingVariantAsync(ctx, default);
        var b = await ai.SuggestListingVariantAsync(ctx, default);
        Assert.Equal(a.Title, b.Title); Assert.Equal(a.Description, b.Description);
        ctx.Seed = 2;
        var c = await ai.SuggestListingVariantAsync(ctx, default);
        Assert.NotEqual(a.Title, c.Title);
        var allowed = System.Text.RegularExpressions.Regex.Matches(ctx.Title + " Blue Aluminum Large", @"[\p{L}\p{N}]+").Select(m => m.Value.ToLowerInvariant()).ToHashSet();
        Assert.All(System.Text.RegularExpressions.Regex.Matches(a.Title, @"[\p{L}\p{N}]+"), m => Assert.Contains(m.Value.ToLowerInvariant(), allowed));
        Assert.Equal(System.Text.RegularExpressions.Regex.Matches(ctx.Description, @"\d+(?:\.\d+)?").Select(m => m.Value).Order(), System.Text.RegularExpressions.Regex.Matches(a.Description, @"\d+(?:\.\d+)?").Select(m => m.Value).Order());
        Assert.True(EbayManager.Api.Common.Text.TextSimilarity.WordOverlapPercent(a.Title, ctx.Title) < 100);
        Assert.Contains("Bộ đề xuất heuristic chưa dùng được gợi ý phong cách", a.Warnings);
    }

    [Fact]
    public async Task None_keeps_product_content_and_variant_endpoint_is_read_only()
    {
        using var factory = new CustomWebAppFactory();
        await factory.InitializeAsync();
        var (client, _, product, account) = await TestAuth.SeedListingContextAsync(factory);
        var id = await TestAuth.CreateDraftAsync(client, product, account);
        var before = await client.GetStringAsync($"/api/listings/{id}");
        using var json = JsonDocument.Parse(before);
        Assert.Equal("Acme Steel Widget", json.RootElement.GetProperty("effectiveTitle").GetString());
        Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("title").ValueKind);
        var suggestion = await client.PostAsJsonAsync($"/api/listings/{id}/ai/variant", new { seed = 2 });
        Assert.Equal(HttpStatusCode.OK, suggestion.StatusCode);
        Assert.Contains("Đề xuất — chưa lưu", await suggestion.Content.ReadAsStringAsync());
        Assert.Equal(before, await client.GetStringAsync($"/api/listings/{id}"));
    }

    [Fact]
    public async Task Content_uses_selected_images_and_reset_restores_product()
    {
        using var factory = new CustomWebAppFactory();
        await factory.InitializeAsync();
        var (client, _, product, account) = await TestAuth.SeedListingContextAsync(factory);
        var ids = new[] { Guid.NewGuid(), Guid.NewGuid() };
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.ProductImages.AddRange(ids.Select((id, i) => new ProductImage { Id = id, ProductId = product, Url = $"https://example.com/{i}.jpg", SortOrder = i + 1 }));
            await db.SaveChangesAsync();
        }
        var listingId = await TestAuth.CreateDraftAsync(client, product, account);
        var response = await client.PutAsJsonAsync($"/api/listings/{listingId}/content", new { title = "Shop unique title", description = "Description with 12 pieces.", imageOrder = ids.Reverse() });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var listing = await db.Listings.Include(l => l.Product).ThenInclude(p => p.Images).Include(l => l.Product).ThenInclude(p => p.Aspects).SingleAsync(l => l.Id == listingId);
            var inventory = scope.ServiceProvider.GetRequiredService<ListingService>().ToInventory(listing);
            Assert.Equal("Shop unique title", inventory.Title);
            Assert.Equal("Description with 12 pieces.", inventory.Description);
            Assert.Equal(new[] { "https://example.com/1.jpg", "https://example.com/0.jpg" }, inventory.ImageUrls);
            Assert.True(await db.AuditLogs.AnyAsync(a => a.Action == "listing.content_update"));
        }
        var reset = await client.PutAsJsonAsync($"/api/listings/{listingId}/content", new { title = "", description = "", imageOrder = Array.Empty<Guid>() });
        var dto = await reset.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Acme Steel Widget", dto.GetProperty("effectiveTitle").GetString());
        Assert.Equal(3, dto.GetProperty("effectiveImageUrls").GetArrayLength());
    }

    [Theory]
    [InlineData("title")]
    [InlineData("description")]
    [InlineData("imageOrder")]
    public async Task Content_rejects_invalid_fields(string field)
    {
        using var factory = new CustomWebAppFactory();
        await factory.InitializeAsync();
        var (client, _, product, account) = await TestAuth.SeedListingContextAsync(factory);
        var id = await TestAuth.CreateDraftAsync(client, product, account);
        object value = field switch { "title" => new string('x', 81), "description" => "Contact me at private@example.com", _ => new[] { Guid.NewGuid() } };
        var result = await client.PutAsJsonAsync($"/api/listings/{id}/content", new Dictionary<string, object> { [field] = value });
        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Contains(field, await result.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData(ListingStatus.Published)]
    [InlineData(ListingStatus.Queued)]
    [InlineData(ListingStatus.Publishing)]
    [InlineData(ListingStatus.Ended)]
    public async Task Noneditable_listing_rejects_content_and_proposal(ListingStatus status)
    {
        using var factory = new CustomWebAppFactory();
        await factory.InitializeAsync();
        var (client, _, product, account) = await TestAuth.SeedListingContextAsync(factory);
        var id = await TestAuth.CreateDraftAsync(client, product, account);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            (await db.Listings.FindAsync(id))!.Status = status;
            await db.SaveChangesAsync();
        }
        var response = await client.PutAsJsonAsync($"/api/listings/{id}/content", new { title = "New title" });
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("listing_not_editable", await response.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/listings/{id}/ai/variant", new { seed = 1 })).StatusCode);
    }

    [Fact]
    public async Task Style_hint_update_validates_and_roundtrips()
    {
        using var factory = new CustomWebAppFactory();
        await factory.InitializeAsync();
        var (client, _, _, account) = await TestAuth.SeedListingContextAsync(factory);
        var path = $"/api/ebay-accounts/{account}/listing-style-hint";
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(path, new { listingStyleHint = new string('x', 301) })).StatusCode);
        var result = await client.PutAsJsonAsync(path, new { listingStyleHint = "  concise title  " });
        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        Assert.Equal("concise title", (await result.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("listingStyleHint").GetString());
    }

    [Fact]
    public async Task Bulk_three_shops_accumulates_titles_and_never_publishes()
    {
        using var factory = new CustomWebAppFactory(); await factory.InitializeAsync();
        var (client, _, product, a1) = await TestAuth.SeedListingContextAsync(factory);
        var (_, _, _, a2) = await TestAuth.SeedListingContextAsync(factory);
        var (_, _, _, a3) = await TestAuth.SeedListingContextAsync(factory);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.ProductAspects.AddRange(new[] { "Kitchen Tool", "Daily Accessory", "Black Large" }.Select((value, index) => new ProductAspect { Id = Guid.NewGuid(), ProductId = product, Name = $"Fact{index}", Value = value }));
            (await db.EbayAccounts.FindAsync(a3))!.ListingStyleHint = "Concise, focus on brand";
            await db.SaveChangesAsync();
        }
        var result = await client.PostAsJsonAsync("/api/listings/bulk", new { productIds = new[] { product }, targets = new[] { a1, a2, a3 }.Select(ebayAccountId => new { ebayAccountId }), variantMode = "ai" });
        result.EnsureSuccessStatusCode();
        var body = await result.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(3, body.GetProperty("created").GetInt32());
        var titles = body.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("variantTitle").GetString()!).ToArray();
        foreach (var title in titles)
        {
            Assert.True(TextSimilarity.WordOverlapPercent(title, "Acme Steel Widget") <= 70);
            Assert.All(titles.Where(t => t != title), other => Assert.True(TextSimilarity.WordOverlapPercent(title, other) <= 70));
        }
        Assert.Equal(3, titles.Distinct().Count());
        Assert.Equal(3, factory.FakeAi.VariantCalls);
        Assert.All(titles.Take(2), title => Assert.Contains(title, factory.FakeAi.LastVariantContext!.UsedTitles));
        Assert.Equal("Concise, focus on brand", factory.FakeAi.LastVariantContext!.StyleHint);
        Assert.Equal(0, factory.FakeSell.PublishCalls);
        using var finalScope = factory.Services.CreateScope();
        Assert.All(await finalScope.ServiceProvider.GetRequiredService<AppDbContext>().Listings.Where(l => l.ProductId == product).ToListAsync(), listing => Assert.Equal(ListingStatus.Draft, listing.Status));
    }

    [Theory]
    [InlineData("none", false)]
    [InlineData("ai", true)]
    public async Task Create_without_variant_or_with_AI_failure_keeps_valid_draft(string mode, bool fail)
    {
        using var factory = new CustomWebAppFactory(); await factory.InitializeAsync();
        var (client, _, product, account) = await TestAuth.SeedListingContextAsync(factory);
        factory.FakeAi.FailVariant = fail;
        var result = await client.PostAsJsonAsync("/api/listings/bulk", new { productIds = new[] { product }, targets = new[] { new { ebayAccountId = account } }, variantMode = mode });
        var body = await result.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1, body.GetProperty("created").GetInt32());
        var item = body.GetProperty("items")[0];
        if (fail) Assert.Equal("Chưa sinh được biến thể, dùng nội dung sản phẩm.", item.GetProperty("variantWarning").GetString());
        var dto = await client.GetFromJsonAsync<JsonElement>($"/api/listings/{item.GetProperty("listingId").GetGuid()}");
        Assert.Equal(JsonValueKind.Null, dto.GetProperty("title").ValueKind);
        Assert.Equal("Acme Steel Widget", dto.GetProperty("effectiveTitle").GetString());
        Assert.Equal("Draft", dto.GetProperty("status").GetString());
        Assert.Equal(fail ? 1 : 0, factory.FakeAi.VariantCalls);
        Assert.Equal(0, factory.FakeSell.PublishCalls);
    }

    [Fact]
    public async Task Single_create_applies_requested_variant_and_hint_null_and_excludes_ended()
    {
        using var factory = new CustomWebAppFactory(); await factory.InitializeAsync();
        var (client, team, product, account) = await TestAuth.SeedListingContextAsync(factory);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Listings.Add(new Listing { Id = Guid.NewGuid(), TeamId = team, ProductId = product, EbayAccountId = account, Status = ListingStatus.Ended, Title = "Excluded ended title", Sku = "OLD-SKU" });
            await db.SaveChangesAsync();
        }
        var response = await client.PostAsJsonAsync("/api/listings", new { productId = product, ebayAccountId = account, variantMode = "ai" });
        response.EnsureSuccessStatusCode();
        Assert.Equal("Acme Kitchen Tool", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString());
        Assert.Null(factory.FakeAi.LastVariantContext!.StyleHint);
        Assert.DoesNotContain("Excluded ended title", factory.FakeAi.LastVariantContext.UsedTitles);
    }

    [Fact]
    public async Task Check_and_fake_publish_job_use_effective_content()
    {
        using var factory = new CustomWebAppFactory(); await factory.InitializeAsync();
        var (client, _, product, account) = await TestAuth.SeedListingContextAsync(factory);
        var id = await TestAuth.CreateDraftAsync(client, product, account);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            (await db.Listings.FindAsync(id))!.Title = new string('x', 81);
            await db.SaveChangesAsync();
        }
        var result = await client.PostAsJsonAsync("/api/listings/check", new { listingIds = new[] { id } });
        Assert.True((await result.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("items")[0].GetProperty("errors").TryGetProperty("title", out _));
        await client.PutAsJsonAsync($"/api/listings/{id}/content", new { title = "Own title for shop", description = "Own factual description." });
        await TestAuth.RunPublishJobAsync(factory, id);
        Assert.Equal(1, factory.FakeSell.PublishCalls);
        var inventory = (Dictionary<string, InventoryItemRequest>)typeof(FakeEbaySellClient).GetField("_inventory", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(factory.FakeSell)!;
        Assert.Equal("Own title for shop", Assert.Single(inventory).Value.Title);
        Assert.Equal("Own factual description.", Assert.Single(inventory).Value.Description);
    }

    [Theory]
    [InlineData(UserRole.Employee, false, 403)]
    [InlineData(UserRole.TeamAdmin, true, 404)]
    [InlineData(UserRole.TeamAdmin, false, 200)]
    public async Task Style_hint_is_scoped_and_admin_only(UserRole role, bool foreignTeam, int expected)
    {
        using var factory = new CustomWebAppFactory(); await factory.InitializeAsync();
        var (_, team, _, account) = await TestAuth.SeedListingContextAsync(factory);
        var client = await UserClient(factory, foreignTeam ? Guid.NewGuid() : team, role, account);
        var response = await client.PutAsJsonAsync($"/api/ebay-accounts/{account}/listing-style-hint", new { listingStyleHint = "Short" });
        Assert.Equal((HttpStatusCode)expected, response.StatusCode);
    }

    [Theory]
    [InlineData(UserRole.Accountant, true, 403)]
    [InlineData(UserRole.Employee, false, 404)]
    public async Task Content_and_proposal_respect_role_and_shop_assignment(UserRole role, bool assign, int expected)
    {
        using var factory = new CustomWebAppFactory(); await factory.InitializeAsync();
        var (admin, team, product, account) = await TestAuth.SeedListingContextAsync(factory);
        var id = await TestAuth.CreateDraftAsync(admin, product, account);
        var client = await UserClient(factory, team, role, assign ? account : null);
        Assert.Equal((HttpStatusCode)expected, (await client.PutAsJsonAsync($"/api/listings/{id}/content", new { title = "Own title" })).StatusCode);
        Assert.Equal((HttpStatusCode)expected, (await client.PostAsJsonAsync($"/api/listings/{id}/ai/variant", new { seed = 1 })).StatusCode);
    }


    [Fact]
    public async Task Http_client_retries_overlap_sanitizes_and_sends_context()
    {
        var handler = new VariantHandler("Acme Steel Widget", "Kitchen Tool");
        var config = new Microsoft.Extensions.Configuration.ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["AI_API_KEY"] = "test-only", ["AI_TEXT_ENDPOINT"] = "https://test.invalid/ai" }).Build();
        var ai = new HttpAiTextClient(new HttpClient(handler), config, Microsoft.Extensions.Logging.Abstractions.NullLogger<HttpAiTextClient>.Instance);
        var ctx = new AiVariantContext { Title = "Acme Steel Widget", Description = "12 pieces.", AspectHints = ["Type=Kitchen Tool"], UsedTitles = ["Acme Steel Widget", "Other prior title"], StyleHint = "Short title", Seed = 4 };
        var result = await ai.SuggestListingVariantAsync(ctx, default);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal("ai", result.Source); Assert.Equal(5, result.Seed);
        Assert.Equal("Kitchen Tool", result.Title);
        Assert.DoesNotContain("example.com", result.Description);
        Assert.Contains("Other prior title", handler.Requests[0]);
        Assert.Contains("Short title", handler.Requests[0]);
        Assert.Contains("Kitchen Tool", handler.Requests[0]);
        Assert.Contains("30 percent", handler.Requests[0]);
    }

    [Fact]
    public async Task Http_client_warns_after_bounded_retry_and_omits_empty_style()
    {
        var handler = new VariantHandler("Acme Steel Widget", "Steel Widget Acme");
        var config = new Microsoft.Extensions.Configuration.ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["AI_API_KEY"] = "test-only", ["AI_TEXT_ENDPOINT"] = "https://test.invalid/ai" }).Build();
        var ai = new HttpAiTextClient(new HttpClient(handler), config, Microsoft.Extensions.Logging.Abstractions.NullLogger<HttpAiTextClient>.Instance);
        var result = await ai.SuggestListingVariantAsync(new AiVariantContext { Title = "Acme Steel Widget", UsedTitles = ["Acme Steel Widget"] }, default);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Contains(result.Warnings, text => text.Contains("100%"));
        Assert.DoesNotContain("Style preference:", handler.Requests[0]);
    }

    [Fact]
    public async Task Sparse_heuristic_warns_without_inventing_a_title()
    {
        var result = await new HeuristicAiTextClient().SuggestListingVariantAsync(new AiVariantContext { Title = "Widget", UsedTitles = ["Widget"], Seed = 8 }, default);
        Assert.Equal("Widget", result.Title);
        Assert.Contains("Biến thể còn giống bản gốc 100%", result.Warnings);
        Assert.Equal("", result.Description);
    }

    [Fact]
    public async Task Null_content_fields_keep_saved_overrides_and_metadata()
    {
        using var factory = new CustomWebAppFactory(); await factory.InitializeAsync();
        var (client, _, product, account) = await TestAuth.SeedListingContextAsync(factory);
        var created = await client.PostAsJsonAsync("/api/listings", new { productId = product, ebayAccountId = account, variantMode = "ai" });
        var dto = await created.Content.ReadFromJsonAsync<JsonElement>();
        var result = await client.PutAsJsonAsync($"/api/listings/{dto.GetProperty("id").GetGuid()}/content", new { title = (string?)null, description = (string?)null, imageOrder = (string[]?)null });
        var after = await result.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(dto.GetProperty("title").GetString(), after.GetProperty("title").GetString());
        Assert.Equal(dto.GetProperty("variantSource").GetString(), after.GetProperty("variantSource").GetString());
    }


    [Fact]
    public void Effective_images_ignore_removed_ids_and_never_readd_unselected_images()
    {
        var a = new ProductImage { Id = Guid.NewGuid(), Url = "https://example.com/a.jpg", SortOrder = 0 };
        var b = new ProductImage { Id = Guid.NewGuid(), Url = "https://example.com/b.jpg", SortOrder = 1 };
        var listing = new Listing { Product = new Product { Title = "Product", Images = [a, b] }, ImageOrderJson = JsonSerializer.Serialize(new[] { Guid.NewGuid(), b.Id }) };
        Assert.Equal(b, Assert.Single(ListingContent.EffectiveImages(listing)));
        listing.ImageOrderJson = JsonSerializer.Serialize(new[] { Guid.NewGuid() });
        Assert.Empty(ListingContent.EffectiveImages(listing));
        listing.ImageOrderJson = "[]";
        Assert.Equal(new[] { a, b }, ListingContent.EffectiveImages(listing));
    }

    [Fact]
    public async Task Apply_helper_does_not_save_changes()
    {
        using var factory = new CustomWebAppFactory(); await factory.InitializeAsync();
        var (client, _, product, account) = await TestAuth.SeedListingContextAsync(factory);
        var id = await TestAuth.CreateDraftAsync(client, product, account);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var listing = (await db.Listings.FindAsync(id))!;
        var variants = new ListingVariantService(db, factory.FakeAi);
        await variants.ApplyAsync(listing, new AiVariantSuggestion { Title = "New title", Description = "New description", Seed = 8 }, "heuristic");
        Assert.Equal("New title", listing.Title); Assert.Equal(8, listing.VariantSeed);
        using var verifyScope = factory.Services.CreateScope();
        Assert.Null((await verifyScope.ServiceProvider.GetRequiredService<AppDbContext>().Listings.FindAsync(id))!.Title);
    }

    [Fact]
    public async Task Content_rejects_repeated_images_and_long_description_and_hint_clear_is_null()
    {
        using var factory = new CustomWebAppFactory(); await factory.InitializeAsync();
        var (client, _, product, account) = await TestAuth.SeedListingContextAsync(factory);
        var id = await TestAuth.CreateDraftAsync(client, product, account);
        Guid image;
        using (var scope = factory.Services.CreateScope()) image = await scope.ServiceProvider.GetRequiredService<AppDbContext>().ProductImages.Where(i => i.ProductId == product).Select(i => i.Id).FirstAsync();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync($"/api/listings/{id}/content", new { imageOrder = new[] { image, image } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync($"/api/listings/{id}/content", new { description = new string('x', 50001) })).StatusCode);
        await client.PutAsJsonAsync($"/api/ebay-accounts/{account}/listing-style-hint", new { listingStyleHint = "Hint" });
        var cleared = await client.PutAsJsonAsync($"/api/ebay-accounts/{account}/listing-style-hint", new { listingStyleHint = " " });
        Assert.Equal(JsonValueKind.Null, (await cleared.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("listingStyleHint").ValueKind);
    }


    [Fact]
    public async Task Heuristic_truncates_at_word_boundary_without_inventing_partial_keywords()
    {
        var title = "Outstanding Aluminum Kitchen Widget Outdoor Household Accessory Durable Lightweight Portable Multipurpose Special Original";
        var result = await new HeuristicAiTextClient().SuggestListingVariantAsync(new AiVariantContext { Title = title, Seed = 1 }, default);
        Assert.True(result.Title.Length <= 80);
        var allowed = title.Split(' ').ToHashSet();
        Assert.All(result.Title.Split(' '), word => Assert.Contains(word, allowed));
    }


    [Theory]
    [InlineData("Acme Model 123456789012", "UPC 123456789012. Contains 12 pieces.", "123456789012")]
    [InlineData("Acme Widget", "Measurements 10.5 20.5 30.5 cm.", "10.5 20.5 30.5")]
    [InlineData("Acme 10 x 10 cm Mat", "A mat.", "10 x 10")]
    [InlineData("Acme 10 × 10 cm Mat", "A mat.", "10 × 10")]
    [InlineData("Acme 10,5 x 10,5 cm Mat", "A mat.", "10,5 x 10,5")]
    [InlineData("Acme 1/2 in Adapter", "An adapter.", "1/2")]
    public async Task Review_numeric_facts_survive_heuristic(string title, string description, string fact)
    {
        var result = await new HeuristicAiTextClient().SuggestListingVariantAsync(new AiVariantContext { Title = title, Description = description, Seed = 0 }, default);
        Assert.Contains(fact, result.Title + " " + result.Description);
        if (title.Contains(fact)) Assert.Contains(fact, result.Title);
        if (description.Contains(fact)) Assert.Contains(fact, result.Description);
        Assert.DoesNotContain("removed", result.Title + result.Description);
    }

    [Fact]
    public async Task Review_numeric_facts_survive_HTTP_and_proposal_save_check_apply()
    {
        const string title = "Acme Model 123456789012";
        const string description = "UPC 123456789012. Measurements 10.5 20.5 30.5 cm. Contains 12 pieces.";
        var handler = new VariantHandler(title) { Description = description };
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["AI_API_KEY"] = "test-only", ["AI_TEXT_ENDPOINT"] = "https://test.invalid/ai" }).Build();
        var http = new HttpAiTextClient(new HttpClient(handler), config, Microsoft.Extensions.Logging.Abstractions.NullLogger<HttpAiTextClient>.Instance);
        var httpSuggestion = await http.SuggestListingVariantAsync(new AiVariantContext { Title = title, Description = description }, default);
        Assert.Equal(title, httpSuggestion.Title); Assert.Equal(description, httpSuggestion.Description);

        using var factory = new CustomWebAppFactory(); await factory.InitializeAsync();
        var (client, _, productId, account) = await TestAuth.SeedListingContextAsync(factory);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var product = (await db.Products.FindAsync(productId))!;
            product.Title = title; product.Description = description;
            await db.SaveChangesAsync();
        }
        factory.FakeAi.VariantHandler = (ctx, ct) => new HeuristicAiTextClient().SuggestListingVariantAsync(ctx, ct);
        var id = await TestAuth.CreateDraftAsync(client, productId, account);
        var proposed = await client.PostAsJsonAsync($"/api/listings/{id}/ai/variant", new { seed = 0 });
        proposed.EnsureSuccessStatusCode();
        var suggestion = (await proposed.Content.ReadFromJsonAsync<AiVariantSuggestion>())!;
        Assert.Contains("123456789012", suggestion.Title); Assert.Contains("10.5 20.5 30.5 cm", suggestion.Description);
        var saved = await client.PutAsJsonAsync($"/api/listings/{id}/content", new { suggestion.Title, suggestion.Description });
        saved.EnsureSuccessStatusCode();
        var check = await client.PostAsJsonAsync("/api/listings/check", new { listingIds = new[] { id } });
        var errors = (await check.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("items")[0].GetProperty("errors");
        Assert.False(errors.TryGetProperty("description", out _)); Assert.False(errors.TryGetProperty("title", out _));
        using var applyScope = factory.Services.CreateScope();
        var applyDb = applyScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var listing = await applyDb.Listings.Include(l => l.Product).ThenInclude(p => p.Aspects).SingleAsync(l => l.Id == id);
        await new ListingVariantService(applyDb, factory.FakeAi).ApplyAsync(listing, httpSuggestion, "ai");
        Assert.Equal(title, listing.Title); Assert.Equal(description, listing.Description);
        Assert.Equal(description, applyScope.ServiceProvider.GetRequiredService<ListingService>().ToInventory(listing).Description);
    }

    [Theory]
    [InlineData("Call +1 (212) 555-0100")]
    [InlineData("Model 123456789012 - call me at 123456789012")]
    [InlineData("Email private@example.com")]
    [InlineData("More info https://example.com/widget")]
    [InlineData("Contact us on WhatsApp")]
    public async Task Review_contact_stays_blocked_in_content_and_precheck(string contact)
    {
        using var factory = new CustomWebAppFactory(); await factory.InitializeAsync();
        var (client, _, productId, account) = await TestAuth.SeedListingContextAsync(factory);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            (await db.Products.FindAsync(productId))!.Description = contact;
            await db.SaveChangesAsync();
        }
        var id = await TestAuth.CreateDraftAsync(client, productId, account);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync($"/api/listings/{id}/content", new { description = contact })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync($"/api/listings/{id}/content", new { title = contact })).StatusCode);
        var check = await client.PostAsJsonAsync("/api/listings/check", new { listingIds = new[] { id } });
        Assert.True((await check.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("items")[0].GetProperty("errors").TryGetProperty("description", out _));
    }

    [Theory]
    [InlineData("Call +1 (212) 555-0100")]
    [InlineData("Model 123456789012 - call me at 123456789012")]
    [InlineData("123456789012")]
    [InlineData("Contact us on WhatsApp")]
    public async Task Review_ambiguous_or_contact_numbers_fail_instead_of_corrupting_facts(string source)
    {
        await Assert.ThrowsAsync<AppException>(() => new HeuristicAiTextClient().SuggestListingVariantAsync(new AiVariantContext { Title = "Acme Widget", Description = source }, default));
    }

    [Fact]
    public async Task Review_sync_emits_effective_image_urls()
    {
        using var factory = new RecordingVariantFactory(); await factory.InitializeAsync();
        var (client, _, product, account) = await TestAuth.SeedListingContextAsync(factory);
        var id = await TestAuth.CreateDraftAsync(client, product, account);
        await TestAuth.RunPublishJobAsync(factory, id);
        factory.Notifier.Listings.Clear();
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ListingSyncJob>().Execute();
        var dto = Assert.Single(factory.Notifier.Listings);
        Assert.Equal("https://example.com/widget.jpg", Assert.Single(dto.EffectiveImageUrls));
    }


    [Fact]
    public void Review_URL_text_is_not_verifiable_identifier_provenance()
    {
        var guard = new ListingVariantTextGuard("Acme Widget", "Visit https://example.com/Model=123456789012", []);
        Assert.NotEmpty(guard.Violations("Model 123456789012"));
    }

    [Fact]
    public async Task Review_HTTP_rejects_identifier_repurposed_as_contact()
    {
        var handler = new VariantHandler("Acme Model 123456789012") { Description = "Call Model 123456789012" };
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["AI_API_KEY"] = "test-only", ["AI_TEXT_ENDPOINT"] = "https://test.invalid/ai" }).Build();
        var http = new HttpAiTextClient(new HttpClient(handler), config, Microsoft.Extensions.Logging.Abstractions.NullLogger<HttpAiTextClient>.Instance);
        await Assert.ThrowsAsync<AppException>(() => http.SuggestListingVariantAsync(new AiVariantContext { Title = "Acme Model 123456789012", Description = "UPC 123456789012" }, default));
    }

    [Fact]
    public async Task Review_generate_and_apply_reject_contact_without_mutating_draft()
    {
        using var factory = new CustomWebAppFactory(); await factory.InitializeAsync();
        var (client, _, product, account) = await TestAuth.SeedListingContextAsync(factory);
        var id = await TestAuth.CreateDraftAsync(client, product, account);
        var unsafeSuggestion = new AiVariantSuggestion { Title = "Acme Widget", Description = "Call +1 (212) 555-0100" };
        factory.FakeAi.VariantHandler = (_, _) => Task.FromResult(unsafeSuggestion);
        Assert.Equal(HttpStatusCode.BadGateway, (await client.PostAsJsonAsync($"/api/listings/{id}/ai/variant", new { seed = 0 })).StatusCode);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var listing = (await db.Listings.FindAsync(id))!;
        await Assert.ThrowsAsync<AppException>(() => new ListingVariantService(db, factory.FakeAi).ApplyAsync(listing, unsafeSuggestion, "ai"));
        Assert.Null(listing.Title); Assert.Null(listing.Description); Assert.Equal(ListingStatus.Draft, listing.Status);
        var second = await client.PostAsJsonAsync("/api/listings", new { productId = product, ebayAccountId = account, sku = "OTHER-SKU", variantMode = "ai" });
        second.EnsureSuccessStatusCode();
        var dto = await second.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Draft", dto.GetProperty("status").GetString());
        Assert.Equal("Chưa sinh được biến thể, dùng nội dung sản phẩm.", dto.GetProperty("variantWarning").GetString());
    }

    [Theory]
    [InlineData("Model", "123456789012")]
    [InlineData("UPC", "123456789012")]
    [InlineData("Model", "ABCD1234")]
    [InlineData("UPC", "ABCD1234")]
    public void Review2_known_identifier_cannot_hide_email(string label, string value)
    {
        var guard = new ListingVariantTextGuard($"Acme Model {value}", $"UPC {value}", []);
        var candidate = $"{label} {value}@example.com";
        Assert.NotEmpty(guard.Violations(candidate));
        string? sanitized = null;
        var exception = Record.Exception(() => sanitized = guard.Sanitize(candidate));
        if (exception is not null) Assert.IsType<AppException>(exception);
        else
        {
            Assert.DoesNotContain("@", sanitized!);
            Assert.Empty(MarketplaceTextGuard.Violations(sanitized));
        }
    }

    [Theory]
    [InlineData("https://example.com/Model=123456789012")]
    [InlineData("Model 123456789012 https://example.com")]
    public void Review2_known_identifier_cannot_exempt_URL_candidate(string candidate)
    {
        var guard = new ListingVariantTextGuard("Acme Model 123456789012", "UPC 123456789012", []);
        Assert.NotEmpty(guard.Violations(candidate));
        string? sanitized = null;
        var exception = Record.Exception(() => sanitized = guard.Sanitize(candidate));
        if (exception is not null) Assert.IsType<AppException>(exception);
        else
        {
            Assert.DoesNotContain("https://", sanitized!);
            Assert.DoesNotContain("www.", sanitized!);
        }
    }

    [Fact]
    public async Task Review2_known_identifier_email_blocked_at_save_precheck_and_apply()
    {
        const string email = "Model 123456789012@example.com";
        using var factory = new CustomWebAppFactory(); await factory.InitializeAsync();
        var (client, _, productId, account) = await TestAuth.SeedListingContextAsync(factory);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var product = (await db.Products.FindAsync(productId))!;
            product.Title = "Acme Model 123456789012"; product.Description = "UPC 123456789012";
            await db.SaveChangesAsync();
        }
        var id = await TestAuth.CreateDraftAsync(client, productId, account);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync($"/api/listings/{id}/content", new { title = email, description = email })).StatusCode);
        using var applyScope = factory.Services.CreateScope();
        var applyDb = applyScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var listing = (await applyDb.Listings.FindAsync(id))!;
        await Assert.ThrowsAsync<AppException>(() => new ListingVariantService(applyDb, factory.FakeAi).ApplyAsync(listing, new AiVariantSuggestion { Title = email, Description = email }, "ai"));
        Assert.Null(listing.Title); Assert.Null(listing.Description);
        // Dữ liệu cũ/lỗi đã lưu cũng phải bị prepublish chặn, độc lập với validation khi lưu mới.
        listing.Title = email; listing.Description = email;
        await applyDb.SaveChangesAsync();
        var check = await client.PostAsJsonAsync("/api/listings/check", new { listingIds = new[] { id } });
        var errors = (await check.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("items")[0].GetProperty("errors");
        Assert.True(errors.TryGetProperty("title", out _)); Assert.True(errors.TryGetProperty("description", out _));
    }

    private sealed class RecordingVariantFactory : CustomWebAppFactory
    {
        public ListingRecorder Notifier { get; } = new();
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureTestServices(services => services.AddSingleton<IRealtimeNotifier>(Notifier));
        }
    }
    private sealed class ListingRecorder : IRealtimeNotifier
    {
        public List<ListingDto> Listings { get; } = [];
        public Task ListingUpdated(Guid teamId, object payload, CancellationToken cancellationToken) { Listings.Add((ListingDto)payload); return Task.CompletedTask; }
        public Task OrderUpdated(Guid teamId, object payload, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task InboxUpdated(Guid teamId, object payload, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task AlertUpdated(Guid teamId, object payload, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task TaskUpdated(Guid teamId, object payload, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class VariantHandler(params string[] titles) : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];
        public string Description { get; set; } = "12 pieces. Email private@example.com";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
            var content = JsonSerializer.Serialize(new { title = titles[Math.Min(Requests.Count - 1, titles.Length - 1)], description = Description });
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { choices = new[] { new { message = new { content } } } }) };
        }
    }

    private static async Task<HttpClient> UserClient(CustomWebAppFactory factory, Guid team, UserRole role, Guid? account)
    {
        var user = new User { Id = Guid.NewGuid(), TeamId = team, Email = $"{Guid.NewGuid()}@example.com", DisplayName = "F3 user", Role = role, IsActive = true };
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            user.PasswordHash = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>().HashPassword(user, "TestPassword123!");
            db.Users.Add(user);
            if (account.HasValue) db.EbayAccountAssignments.Add(new EbayAccountAssignment { EbayAccountId = account.Value, UserId = user.Id });
            await db.SaveChangesAsync();
        }
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await TestAuth.LoginAsync(client, user.Email, "TestPassword123!"));
        return client;
    }
}

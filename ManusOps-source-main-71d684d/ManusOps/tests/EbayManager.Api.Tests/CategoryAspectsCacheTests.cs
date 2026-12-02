using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using EbayManager.Api.Common.Security;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Integrations.Ebay;
using EbayManager.Api.Features.SourceProducts;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EbayManager.Api.Tests;

public class CategoryAspectsCacheTests
{
    [Fact]
    public async Task Parser_preserves_metadata_values_and_ebay_order()
    {
        var client = ParserClient("""
            {"aspects":[{"localizedAspectName":"Format","aspectConstraint":{
              "aspectRequired":true,"aspectUsage":"RECOMMENDED","aspectMode":"SELECTION_ONLY",
              "itemToAspectCardinality":"MULTI","aspectDataType":"STRING","aspectMaxLength":65,
              "aspectEnabledForVariations":true},"aspectValues":[{"localizedValue":"Hardcover"},{"localizedValue":"Paperback"}]},
              {"localizedAspectName":"Publication Year","aspectConstraint":{"aspectUsage":"OPTIONAL","aspectDataType":"NUMBER"}}]}
            """);
        var aspects = await client.GetCategoryAspectsAsync("parser-token", "EBAY_US", "1234", default);
        Assert.Equal(new[] { "Format", "Publication Year" }, aspects.Select(a => a.Name));
        var metadata = JsonSerializer.SerializeToElement(aspects[0], JsonSerializerOptions.Web);
        Assert.Equal("SELECTION_ONLY", metadata.GetProperty("mode").GetString());
        Assert.Equal("MULTI", metadata.GetProperty("cardinality").GetString());
        Assert.Equal("STRING", metadata.GetProperty("dataType").GetString());
        Assert.Equal(65, metadata.GetProperty("maxLength").GetInt32());
        Assert.True(metadata.GetProperty("enabledForVariations").GetBoolean());
        Assert.True(aspects[0].Required);
        Assert.True(aspects[0].Recommended);
        Assert.Equal("REQUIRED", metadata.GetProperty("usage").GetString());
        Assert.Equal(new[] { "Hardcover", "Paperback" }, metadata.GetProperty("values").EnumerateArray().Select(x => x.GetString()));
        Assert.False(metadata.GetProperty("valuesTruncated").GetBoolean());
    }

    [Theory]
    [InlineData(300, false)]
    [InlineData(301, true)]
    public async Task Parser_limits_values_without_reordering(int count, bool truncated)
    {
        var json = JsonSerializer.Serialize(new { aspects = new[] { new {
            localizedAspectName = "Color", aspectConstraint = new { aspectMode = "FREE_TEXT" },
            aspectValues = Enumerable.Range(0, count).Select(i => new { localizedValue = $"Value {i}" }) } } });
        var aspects = await ParserClient(json).GetCategoryAspectsAsync("parser-token", "EBAY_US", "1234", default);
        var metadata = JsonSerializer.SerializeToElement(Assert.Single(aspects), JsonSerializerOptions.Web);
        Assert.Equal(300, metadata.GetProperty("values").GetArrayLength());
        Assert.Equal("Value 299", metadata.GetProperty("values")[299].GetString());
        Assert.Equal(truncated, metadata.GetProperty("valuesTruncated").GetBoolean());
    }

    [Fact]
    public async Task Ten_reads_share_database_cache_and_admin_refresh_fetches_again()
    {
        await using var factory = new CustomWebAppFactory();
        var client = await LoginAsync(factory);
        var first = await ReadAspectsAsync(client);
        Assert.False(first.GetProperty("fromCache").GetBoolean());
        Assert.Equal("v1", first.GetProperty("categoryTreeVersion").GetString());
        Assert.True(first.GetProperty("leaf").GetBoolean());
        Assert.NotEmpty(first.GetProperty("categoryName").GetString()!);
        Assert.NotEmpty(first.GetProperty("categoryPath").GetString()!);
        for (var i = 1; i < 10; i++)
        {
            var next = await ReadAspectsAsync(client);
            Assert.True(next.GetProperty("fromCache").GetBoolean());
            Assert.Equal(first.GetProperty("fetchedAt").GetString(), next.GetProperty("fetchedAt").GetString());
        }
        Assert.Equal(1, factory.FakeSell.CategoryAspectCalls);
        Assert.Equal(1, factory.FakeSell.CategoryCalls);
        var refreshed = await ReadAspectsAsync(client, "&refresh=true");
        Assert.False(refreshed.GetProperty("fromCache").GetBoolean());
        Assert.Equal(2, factory.FakeSell.CategoryAspectCalls);
    }

    [Fact]
    public async Task Tree_version_change_invalidates_cached_aspects()
    {
        await using var factory = new CustomWebAppFactory();
        var client = await LoginAsync(factory);
        await ReadAspectsAsync(client);
        factory.FakeSell.CategoryTreeVersion = "v2";
        var body = await ReadAspectsAsync(client);
        Assert.False(body.GetProperty("fromCache").GetBoolean());
        Assert.Equal("v2", body.GetProperty("categoryTreeVersion").GetString());
        Assert.Equal(2, factory.FakeSell.CategoryAspectCalls);
    }

    [Fact]
    public async Task Cache_key_includes_marketplace_and_category()
    {
        await using var factory = new CustomWebAppFactory();
        var client = await LoginAsync(factory);
        await ReadAspectsAsync(client);
        (await client.GetAsync("/api/ebay/category-aspects?marketplaceId=EBAY_GB&categoryId=1234")).EnsureSuccessStatusCode();
        (await client.GetAsync("/api/ebay/category-aspects?marketplaceId=EBAY_US&categoryId=5678")).EnsureSuccessStatusCode();
        Assert.Equal(3, factory.FakeSell.CategoryAspectCalls);
    }

    [Fact]
    public async Task Team_without_any_shop_can_read_aspects_and_category_suggestions()
    {
        await using var factory = new CustomWebAppFactory();
        var (client, _, _) = await CreateActorAsync(factory, UserRole.Employee);
        using (var scope = factory.Services.CreateScope())
            Assert.Empty(await scope.ServiceProvider.GetRequiredService<AppDbContext>().EbayAccounts.ToListAsync());
        var body = await ReadAspectsAsync(client);
        Assert.NotEmpty(body.GetProperty("aspects").EnumerateArray());
        var suggestions = await client.GetAsync("/api/ebay/category-suggestions?marketplaceId=EBAY_US&q=widget");
        suggestions.EnsureSuccessStatusCode();
        Assert.Contains("1234", await suggestions.Content.ReadAsStringAsync());
        Assert.True(factory.FakeEbay.ApplicationTokenCalls > 0);
        Assert.All(factory.FakeSell.TaxonomyTokens, token => Assert.Equal("fake-application-token", token));
    }

    [Theory]
    [InlineData("")]
    [InlineData("9999")]
    [InlineData("0000")]
    public async Task Missing_parent_or_unknown_category_returns_field_validation(string category)
    {
        await using var factory = new CustomWebAppFactory();
        var client = await LoginAsync(factory);
        var response = await client.GetAsync($"/api/ebay/category-aspects?marketplaceId=EBAY_US&categoryId={category}");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("validation_error", body);
        Assert.Contains("categoryId", body);
        Assert.Equal(0, factory.FakeSell.CategoryAspectCalls);
    }

    [Theory]
    [InlineData(UserRole.Employee)]
    [InlineData(UserRole.Accountant)]
    public async Task Read_only_taxonomy_is_allowed_but_refresh_requires_admin(UserRole role)
    {
        await using var factory = new CustomWebAppFactory();
        var (client, _, _) = await CreateActorAsync(factory, role);
        await ReadAspectsAsync(client);
        var denied = await client.GetAsync("/api/ebay/category-aspects?categoryId=1234&refresh=true");
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Equal(1, factory.FakeSell.CategoryAspectCalls);
    }

    [Fact]
    public async Task Taxonomy_requires_authentication()
    {
        await using var factory = new CustomWebAppFactory();
        var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/ebay/category-aspects?categoryId=1234")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/ebay/category-suggestions?q=widget")).StatusCode);
    }

    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    public async Task Application_token_rejection_uses_latest_visible_shop_and_warns(int status)
    {
        await using var factory = new CustomWebAppFactory();
        var (client, teamId, actorId) = await CreateActorAsync(factory, UserRole.Employee);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var protector = scope.ServiceProvider.GetRequiredService<ITokenProtector>();
            var older = Account(teamId, "visible-shop-token", protector, DateTimeOffset.UtcNow.AddDays(-1));
            older.Assignments.Add(new EbayAccountAssignment { EbayAccountId = older.Id, UserId = actorId });
            db.EbayAccounts.AddRange(older, Account(teamId, "hidden-shop-token", protector, DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();
        }
        factory.FakeSell.ApplicationTaxonomyFailure = status;
        var body = await ReadAspectsAsync(client);
        Assert.NotEmpty(body.GetProperty("aspects").EnumerateArray());
        Assert.NotEmpty(body.GetProperty("warnings").EnumerateArray());
        Assert.Contains("visible-shop-token", factory.FakeSell.TaxonomyTokens);
        Assert.DoesNotContain("hidden-shop-token", factory.FakeSell.TaxonomyTokens);
        var output = body.GetRawText();
        Assert.DoesNotContain("visible-shop-token", output);
        Assert.DoesNotContain("fake-application-token", output);
        // Cache chỉ chứa metadata công khai, không mang cảnh báo dùng shop của actor trước sang actor sau.
        factory.FakeSell.ApplicationTaxonomyFailure = null;
        var cached = await ReadAspectsAsync(client);
        Assert.True(cached.GetProperty("fromCache").GetBoolean());
        Assert.Empty(cached.GetProperty("warnings").EnumerateArray());
    }

    [Theory]
    [InlineData(401)]
    [InlineData(503)]
    public async Task Provider_failure_without_shop_returns_empty_with_warning_and_is_not_cached(int status)
    {
        await using var factory = new CustomWebAppFactory();
        var client = await LoginAsync(factory);
        factory.FakeSell.ApplicationTaxonomyFailure = status;
        var body = await ReadAspectsAsync(client);
        Assert.Empty(body.GetProperty("aspects").EnumerateArray());
        Assert.Contains(body.GetProperty("warnings").EnumerateArray(), w => w.GetString()!.StartsWith("Chưa lấy được aspect từ eBay"));
        factory.FakeSell.ApplicationTaxonomyFailure = null;
        var recovered = await ReadAspectsAsync(client);
        Assert.False(recovered.GetProperty("fromCache").GetBoolean());
        Assert.NotEmpty(recovered.GetProperty("aspects").EnumerateArray());
    }

    [Fact]
    public async Task Product_category_persists_null_preserves_and_listing_uses_it()
    {
        await using var factory = new CustomWebAppFactory();
        await factory.InitializeAsync();
        var (client, _, productId, accountId) = await TestAuth.SeedListingContextAsync(factory);
        var request = await SaveRequestAsync(client, productId);
        request["categoryId"] = " 5678 ";
        request["marketplaceId"] = " ebay_us ";
        var saved = await SaveAsync(client, productId, request);
        Assert.Equal("5678", saved.GetProperty("categoryId").GetString());
        Assert.Equal("EBAY_US", saved.GetProperty("marketplaceId").GetString());
        request["categoryId"] = null;
        request["marketplaceId"] = null;
        saved = await SaveAsync(client, productId, request);
        Assert.Equal("5678", saved.GetProperty("categoryId").GetString());
        Assert.Equal("EBAY_US", saved.GetProperty("marketplaceId").GetString());
        var created = await client.PostAsJsonAsync("/api/listings", new {
            productId, ebayAccountId = accountId, marketplaceId = "EBAY_US", quantity = 1, price = 10,
            currency = "USD", itemLocation = "Austin, TX", merchantLocationKey = "default",
            fulfillmentPolicyId = "ful-1", paymentPolicyId = "pay-1", returnPolicyId = "ret-1" });
        created.EnsureSuccessStatusCode();
        var listing = await created.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("5678", listing.GetProperty("categoryId").GetString());
        Assert.Equal("Draft", listing.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Ai_uses_product_category_without_shop_and_does_not_invent_fallback_aspects()
    {
        await using var factory = new CustomWebAppFactory();
        await factory.InitializeAsync();
        var (client, _, productId, _) = await TestAuth.SeedListingContextAsync(factory);
        var request = await SaveRequestAsync(client, productId);
        request["categoryId"] = "1234";
        request["marketplaceId"] = "EBAY_GB";
        await SaveAsync(client, productId, request);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.EbayAccounts.RemoveRange(db.EbayAccounts);
            await db.SaveChangesAsync();
        }
        factory.FakeSell.ApplicationTaxonomyFailure = 401;
        var response = await client.PostAsJsonAsync($"/api/products/{productId}/ai/aspects", new { });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("1234", body.GetProperty("categoryId").GetString());
        Assert.Equal("EBAY_GB", body.GetProperty("marketplaceId").GetString());
        Assert.Empty(body.GetProperty("suggestions").EnumerateObject());
        Assert.Empty(body.GetProperty("missingRequiredAspects").EnumerateArray());
        Assert.NotEmpty(body.GetProperty("warnings").EnumerateArray());
    }

    [Fact]
    public async Task Employee_in_other_team_cannot_read_or_modify_product_category()
    {
        await using var factory = new CustomWebAppFactory();
        await factory.InitializeAsync();
        var (owner, _, productId, _) = await TestAuth.SeedListingContextAsync(factory);
        var request = await SaveRequestAsync(owner, productId);
        request["categoryId"] = "5678";
        await SaveAsync(owner, productId, request);
        var (outsider, _, _) = await CreateActorAsync(factory, UserRole.Employee);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync($"/api/products/{productId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.PutAsJsonAsync($"/api/products/{productId}", request)).StatusCode);
    }

    [Fact]
    public async Task Expired_cache_is_refetched_after_seven_days()
    {
        await using var factory = new CustomWebAppFactory();
        var client = await LoginAsync(factory);
        await ReadAspectsAsync(client);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var cached = await db.EbayCategoryAspectCache.SingleAsync();
            cached.FetchedAt = DateTimeOffset.UtcNow.AddDays(-7).AddMinutes(-1);
            await db.SaveChangesAsync();
        }
        Assert.False((await ReadAspectsAsync(client)).GetProperty("fromCache").GetBoolean());
        Assert.Equal(2, factory.FakeSell.CategoryAspectCalls);
    }

    [Fact]
    public async Task Ai_applied_sources_survive_unchanged_save_but_manual_edit_becomes_user()
    {
        await using var factory = new CustomWebAppFactory();
        await factory.InitializeAsync();
        var (client, _, productId, _) = await TestAuth.SeedListingContextAsync(factory);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var product = await db.Products.Include(p => p.Aspects).SingleAsync(p => p.Id == productId);
            product.Aspects.First(a => a.Name == "Type").Value = "";
            product.AiProcessingStatus = ProcessingStatus.Ready;
            product.AiSuggestedAspectsJson = """{"Brand":"Must not overwrite","Type":"Widget","Color":"Blue"}""";
            await db.SaveChangesAsync();
        }
        (await client.PostAsync($"/api/products/{productId}/ai/apply", null)).EnsureSuccessStatusCode();
        var request = await SaveRequestAsync(client, productId);
        var aspects = request["aspects"]!.AsArray();
        Assert.Equal("Acme", aspects.First(a => a!["name"]!.GetValue<string>() == "Brand")!["value"]!.GetValue<string>());
        foreach (var name in new[] { "Type", "Color" })
            Assert.Equal("ai", aspects.First(a => a!["name"]!.GetValue<string>() == name)!["source"]!.GetValue<string>());
        var color = aspects.First(a => a!["name"]!.GetValue<string>() == "Color")!;
        color["source"] = "user";
        var unchanged = await SaveAsync(client, productId, request);
        Assert.Equal("ai", unchanged.GetProperty("aspects").EnumerateArray().First(a => a.GetProperty("name").GetString() == "Color").GetProperty("source").GetString());
        color["value"] = "Red";
        color["source"] = "crawl";
        var changed = await SaveAsync(client, productId, request);
        Assert.Equal("user", changed.GetProperty("aspects").EnumerateArray().First(a => a.GetProperty("name").GetString() == "Color").GetProperty("source").GetString());
        Assert.Equal(new[] { 0, 1, 2 }, changed.GetProperty("aspects").EnumerateArray().Select(a => a.GetProperty("sortOrder").GetInt32()));
    }

    [Theory]
    [InlineData("categoryId", 41)]
    [InlineData("marketplaceId", 21)]
    public async Task Product_category_fields_validate_length(string field, int length)
    {
        await using var factory = new CustomWebAppFactory();
        await factory.InitializeAsync();
        var (client, _, productId, _) = await TestAuth.SeedListingContextAsync(factory);
        var request = await SaveRequestAsync(client, productId);
        request[field] = new string('1', length);
        var response = await client.PutAsJsonAsync($"/api/products/{productId}", request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(field, await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Import_and_legacy_convert_record_crawl_origin_and_order(bool convert)
    {
        await using var factory = new CustomWebAppFactory();
        var client = await LoginAsync(factory);
        Guid productId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var actor = await db.Users.SingleAsync(x => x.Email == CustomWebAppFactory.AdminEmail);
            var team = await db.Teams.FirstAsync();
            var service = scope.ServiceProvider.GetRequiredService<SourceProductService>();
            var imported = await service.ImportAsync(actor, team.Id, new ImportSourceProductRequest
            {
                Source = "Walmart", SourceProductId = "123456789", SourceUrl = "https://www.walmart.com/ip/widget/123456789",
                Title = "Acme Steel Widget", Description = "Steel widget", Price = 10, Currency = "USD",
                Images = ["https://i5.walmartimages.com/widget.jpg"],
                ItemSpecifics = new() { ["Brand"] = "Acme", ["Type"] = "Widget" }
            }, default);
            productId = imported.ProductId!.Value;
            if (convert)
            {
                var source = await db.SourceProducts.SingleAsync(s => s.Id == imported.SourceProductId);
                source.ProductId = null;
                await db.SaveChangesAsync();
                db.ChangeTracker.Clear();
                productId = await service.ConvertAsync(actor, source.Id, default);
            }
        }
        var result = await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}");
        Assert.Equal(new[] { "Brand", "Type" }, result.GetProperty("aspects").EnumerateArray().Select(a => a.GetProperty("name").GetString()));
        Assert.All(result.GetProperty("aspects").EnumerateArray(), a => Assert.Equal("crawl", a.GetProperty("source").GetString()));
        Assert.Equal(new[] { 0, 1 }, result.GetProperty("aspects").EnumerateArray().Select(a => a.GetProperty("sortOrder").GetInt32()));
    }

    [Fact]
    public async Task Concurrent_reads_share_one_aspect_fetch()
    {
        await using var factory = new CustomWebAppFactory();
        var client = await LoginAsync(factory);
        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => ReadAspectsAsync(client)));
        Assert.Single(responses, r => !r.GetProperty("fromCache").GetBoolean());
        Assert.Equal(1, factory.FakeSell.CategoryAspectCalls);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "{\"categoryTreeId\":\"0\",\"categoryTreeVersion\":\"117\"}", "117")]
    [InlineData(HttpStatusCode.OK, "{}", null)]
    [InlineData(HttpStatusCode.ServiceUnavailable, "{}", null)]
    [InlineData(HttpStatusCode.Unauthorized, "{}", null)]
    public async Task Tree_version_parser_returns_version_or_null_on_failure(HttpStatusCode status, string json, string? expected)
    {
        var client = new EbaySellClient(new HttpClient(new JsonHandler(json, status)),
            Options.Create(new EbayAuthOptions { Environment = "Sandbox" }), NullLogger<EbaySellClient>.Instance);
        Assert.Equal(expected, await client.GetCategoryTreeVersionAsync("parser-token", "EBAY_US", default));
    }

    [Fact]
    public async Task Application_token_cache_survives_separate_http_scopes()
    {
        await using var factory = new CustomWebAppFactory { UseRealEbayAuth = true };
        var handler = new TokenHandler();
        await using var configured = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.ConfigureAll<HttpClientFactoryOptions>(options =>
                options.HttpMessageHandlerBuilderActions.Add(b => b.PrimaryHandler = handler))));
        for (var i = 0; i < 2; i++)
        {
            using var scope = configured.Services.CreateScope();
            var auth = scope.ServiceProvider.GetRequiredService<IEbayAuthClient>();
            Assert.IsType<EbayAuthClient>(auth);
            Assert.Equal("fixture-application-token", await auth.GetApplicationTokenAsync(default));
        }
        Assert.Equal(1, handler.Calls);
    }

    private sealed class TokenHandler : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            Assert.Equal("api.sandbox.ebay.com", request.RequestUri!.Host);
            Assert.Equal("/identity/v1/oauth2/token", request.RequestUri.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"access_token":"fixture-application-token","expires_in":7200}""", Encoding.UTF8, "application/json")
            });
        }
    }

    private static EbaySellClient ParserClient(string json) => new(new HttpClient(new JsonHandler(json)),
        Options.Create(new EbayAuthOptions { Environment = "Sandbox" }), NullLogger<EbaySellClient>.Instance);

    private sealed class JsonHandler(string json, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
    }

    private static async Task<HttpClient> LoginAsync(CustomWebAppFactory factory)
    {
        await factory.InitializeAsync();
        var client = factory.CreateClient();
        var token = await TestAuth.LoginAsync(client, CustomWebAppFactory.AdminEmail, CustomWebAppFactory.AdminPassword);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<(HttpClient Client, Guid TeamId, Guid ActorId)> CreateActorAsync(CustomWebAppFactory factory, UserRole role)
    {
        await factory.InitializeAsync();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var team = new Team { Id = Guid.NewGuid(), Name = "Taxonomy team", IsActive = true };
        var actor = new User { Id = Guid.NewGuid(), TeamId = team.Id, Email = $"taxonomy-{Guid.NewGuid():N}@example.com",
            DisplayName = "Taxonomy reader", Role = role, IsActive = true };
        actor.PasswordHash = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>().HashPassword(actor, "ReaderPassword123!");
        db.Teams.Add(team);
        db.Users.Add(actor);
        await db.SaveChangesAsync();
        var client = factory.CreateClient();
        var token = await TestAuth.LoginAsync(client, actor.Email, "ReaderPassword123!");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return (client, team.Id, actor.Id);
    }

    private static EbayAccount Account(Guid teamId, string token, ITokenProtector protector, DateTimeOffset connectedAt) => new()
    {
        Id = Guid.NewGuid(), TeamId = teamId, Environment = "Sandbox", EbayUserId = Guid.NewGuid().ToString("N"),
        Username = "taxonomy-seller", Status = EbayAccountStatus.Active, ConnectedAt = connectedAt,
        EncryptedAccessToken = protector.Protect(token), EncryptedRefreshToken = protector.Protect("refresh-test"),
        AccessTokenExpiresAt = DateTimeOffset.UtcNow.AddHours(2)
    };

    private static async Task<JsonElement> ReadAspectsAsync(HttpClient client, string extra = "")
    {
        var response = await client.GetAsync("/api/ebay/category-aspects?marketplaceId=EBAY_US&categoryId=1234" + extra);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonObject> SaveRequestAsync(HttpClient client, Guid productId)
    {
        var product = (await client.GetFromJsonAsync<JsonObject>($"/api/products/{productId}"))!;
        product["imageUrls"] = new JsonArray(product["images"]!.AsArray().Select(i => JsonValue.Create(i!["url"]!.GetValue<string>())).ToArray());
        return product;
    }

    private static async Task<JsonElement> SaveAsync(HttpClient client, Guid productId, JsonObject request)
    {
        var response = await client.PutAsJsonAsync($"/api/products/{productId}", request);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }
}

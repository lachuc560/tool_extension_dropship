using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.ApiKeys;
using EbayManager.Api.Features.CsvStudio;
using EbayManager.Api.Integrations.Ai;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

public class CsvStudioTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _baseFactory;

    public CsvStudioTests(CustomWebAppFactory factory)
    {
        _baseFactory = factory;
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<RecordedRequest> Requests { get; } = [];
        public Func<HttpRequestMessage, HttpResponseMessage>? Responder { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            var headers = request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value), StringComparer.OrdinalIgnoreCase);
            Requests.Add(new RecordedRequest(request.Method.Method, request.RequestUri?.PathAndQuery ?? string.Empty, headers, body));

            if (Responder is not null)
            {
                return Responder(request);
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"ok":true,"echo":true}""", Encoding.UTF8, "application/json"),
            };
        }
    }

    private sealed record RecordedRequest(string Method, string PathAndQuery, Dictionary<string, string> Headers, string Body);

    private Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> WithMockStudio(RecordingHandler handler) =>
        _baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureTestServices(services =>
            {
                services.AddHttpClient(CsvStudioOptions.HttpClientName)
                    .ConfigurePrimaryHttpMessageHandler(() => handler);
            });
        });

    private async Task<HttpClient> AsUserAsync(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory, UserRole role)
    {
        var email = $"{Guid.NewGuid():N}@test.local";
        const string password = "UserTestPassword123!";
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var team = new Team { Id = Guid.NewGuid(), Name = $"Team {Guid.NewGuid():N}", IsActive = true };
            db.Teams.Add(team);
            var user = new User { Id = Guid.NewGuid(), Email = email, DisplayName = $"{role} User", Role = role, TeamId = team.Id, IsActive = true };
            user.PasswordHash = new PasswordHasher<User>().HashPassword(user, password);
            db.Users.Add(user);
            await db.SaveChangesAsync();
        }

        var client = factory.CreateClient();
        var token = await TestAuth.LoginAsync(client, email, password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    [Fact]
    public async Task Unauthenticated_requests_to_csv_studio_are_rejected_with_401()
    {
        var handler = new RecordingHandler();
        using var factory = WithMockStudio(handler);
        var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/csv-studio/session")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/csv-studio/bootstrap")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PutAsJsonAsync("/api/csv-studio/config", new { markupPct = 0.5 })).StatusCode);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Extension_ingest_routes_accept_valid_manusops_emk_live_key_and_reject_invalid_or_revoked()
    {
        var handler = new RecordingHandler();
        using var factory = WithMockStudio(handler);
        string plaintextKey;
        Guid keyId;
        User actor;

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var team = new Team { Id = Guid.NewGuid(), Name = "Cửa hàng chính", IsActive = true };
            db.Teams.Add(team);
            actor = new User
            {
                Id = Guid.NewGuid(),
                Email = $"{Guid.NewGuid():N}@test.local",
                DisplayName = "System Admin",
                Role = UserRole.SystemAdmin,
                TeamId = team.Id,
                IsActive = true,
                PasswordHash = "unused",
            };
            db.Users.Add(actor);
            await db.SaveChangesAsync();

            var apiKeys = scope.ServiceProvider.GetRequiredService<ApiKeyService>();
            var created = await apiKeys.CreateAsync(actor, team.Id, "Chrome extension", CancellationToken.None);
            plaintextKey = created.Plaintext;
            keyId = created.Record.Id;
        }

        var client = factory.CreateClient();

        using var pingReq = new HttpRequestMessage(HttpMethod.Get, "/api/ingest/ping");
        pingReq.Headers.TryAddWithoutValidation("Authorization", $"Bearer {plaintextKey}");
        var pingRes = await client.SendAsync(pingReq);
        Assert.Equal(HttpStatusCode.OK, pingRes.StatusCode);
        Assert.Single(handler.Requests);
        Assert.False(handler.Requests[0].Headers.ContainsKey("Authorization"));
        var decodedName = Encoding.UTF8.GetString(Convert.FromBase64String(handler.Requests[0].Headers[CsvStudioOptions.VerifiedKeyNameHeader]));
        Assert.Contains("Chrome extension", decodedName);
        Assert.Contains("System Admin", decodedName);
        Assert.Equal(actor.Id.ToString(), handler.Requests[0].Headers[CsvStudioOptions.OwnerHeader]);
        Assert.False(string.IsNullOrWhiteSpace(handler.Requests[0].Headers[CsvStudioOptions.TeamHeader]));

        using var badReq = new HttpRequestMessage(HttpMethod.Get, "/api/ingest/ping");
        badReq.Headers.TryAddWithoutValidation("Authorization", "Bearer emk_live_000000000000000000000000000000000000000000000000");
        var badRes = await client.SendAsync(badReq);
        Assert.Equal(HttpStatusCode.Unauthorized, badRes.StatusCode);
        Assert.Single(handler.Requests);

        using (var scope = factory.Services.CreateScope())
        {
            var apiKeys = scope.ServiceProvider.GetRequiredService<ApiKeyService>();
            await apiKeys.RevokeAsync(actor, keyId, CancellationToken.None);
        }
        using var revokedReq = new HttpRequestMessage(HttpMethod.Get, "/api/ingest/ping");
        revokedReq.Headers.TryAddWithoutValidation("Authorization", $"Bearer {plaintextKey}");
        var revokedRes = await client.SendAsync(revokedReq);
        Assert.Equal(HttpStatusCode.Unauthorized, revokedRes.StatusCode);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task Ingest_extract_page_with_emk_live_key_auto_syncs_into_dropship_products_and_deduplicates()
    {
        var crawlCount = 0;
        var handler = new RecordingHandler
        {
            Responder = _ =>
            {
                crawlCount++;
                var imgs = crawlCount == 1
                    ? """["https://pub-demo.r2.dev/images/a.jpg","https://pub-demo.r2.dev/images/b.jpg"]"""
                    : """["https://pub-demo.r2.dev/images/a.jpg","https://pub-demo.r2.dev/images/b.jpg","https://pub-demo.r2.dev/images/c.jpg"]""";
                var body = $$"""
                {
                  "ok": true,
                  "product": {
                    "id": "p_sync_1",
                    "source_site": "soho-home",
                    "source_product_id": "archie-lamp-sync",
                    "source_url": "https://www.sohohome.com/us/products/archie-table-lamp",
                    "title": "Archie Table Lamp, US",
                    "brand": "Soho Home",
                    "price": 455,
                    "currency": "USD",
                    "images": {{imgs}},
                    "originalImages": ["https://assets.sohohome.com/a.jpg","https://assets.sohohome.com/b.jpg","https://assets.sohohome.com/c.jpg"],
                    "description": "Brass table lamp.",
                    "specs": { "Material": "Brass", "Dimensions": "H40cm" },
                    "in_stock_count": 2,
                    "variant_count": 2,
                    "edits": { "ebayCategoryId": "112581", "ebayCategoryName": "Lamps" }
                  }
                }
                """;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(body, Encoding.UTF8, "application/json"),
                };
            },
        };

        using var factory = WithMockStudio(handler);
        string plaintextKey;
        string email = $"{Guid.NewGuid():N}@test.local";
        const string password = "SyncTestPassword123!";
        Guid teamId;

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var team = new Team { Id = Guid.NewGuid(), Name = "Dropship Team", IsActive = true };
            db.Teams.Add(team);
            teamId = team.Id;
            var user = new User
            {
                Id = Guid.NewGuid(),
                Email = email,
                DisplayName = "Seller Sync",
                Role = UserRole.Employee,
                TeamId = team.Id,
                IsActive = true,
            };
            user.PasswordHash = new PasswordHasher<User>().HashPassword(user, password);
            db.Users.Add(user);
            await db.SaveChangesAsync();

            var apiKeys = scope.ServiceProvider.GetRequiredService<ApiKeyService>();
            plaintextKey = (await apiKeys.CreateAsync(user, team.Id, "CSV Extension", CancellationToken.None)).Plaintext;
        }

        var client = factory.CreateClient();

        using var req1 = new HttpRequestMessage(HttpMethod.Post, "/api/ingest/extract-page")
        {
            Content = new StringContent("""{"url":"https://www.sohohome.com/us/products/archie-table-lamp"}""", Encoding.UTF8, "application/json"),
        };
        req1.Headers.TryAddWithoutValidation("Authorization", $"Bearer {plaintextKey}");
        var res1 = await client.SendAsync(req1);
        Assert.Equal(HttpStatusCode.OK, res1.StatusCode);
        var json1 = await res1.Content.ReadFromJsonAsync<JsonElement>();
        var productId = json1.GetProperty("dropshipProductId").GetGuid();

        var jwt = await TestAuth.LoginAsync(client, email, password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        var fetched = await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}");
        Assert.Equal("Dropship", fetched.GetProperty("channel").GetString());
        Assert.Equal("Website", fetched.GetProperty("source").GetString());
        Assert.Equal("Archie Table Lamp, US", fetched.GetProperty("title").GetString());
        Assert.Equal("112581", fetched.GetProperty("categoryId").GetString());
        Assert.Equal(["Lamps", "Soho Home"], fetched.GetProperty("tags").EnumerateArray().Select(t => t.GetString()!).ToArray());
        Assert.Equal("Ready", fetched.GetProperty("imageProcessingStatus").GetString());
        Assert.Equal("NeedsReview", fetched.GetProperty("enrichmentStatus").GetString());
        Assert.False(fetched.GetProperty("canCreateListing").GetBoolean());
        Assert.Equal(2, fetched.GetProperty("images").GetArrayLength());

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var row = await db.Products.FindAsync(productId);
            row!.Title = "Manual Edited Lamp Title";
            row.TagsJson = """["Custom VIP"]""";
            row.HasUserEdits = true;
            await db.SaveChangesAsync();
        }

        using var req2 = new HttpRequestMessage(HttpMethod.Post, "/api/ingest/extract-page")
        {
            Content = new StringContent("""{"url":"https://www.sohohome.com/us/products/archie-table-lamp"}""", Encoding.UTF8, "application/json"),
        };
        req2.Headers.TryAddWithoutValidation("Authorization", $"Bearer {plaintextKey}");
        var res2 = await client.SendAsync(req2);
        Assert.Equal(HttpStatusCode.OK, res2.StatusCode);
        var json2 = await res2.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(productId, json2.GetProperty("dropshipProductId").GetGuid());

        var after = await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}");
        Assert.Equal("Manual Edited Lamp Title", after.GetProperty("title").GetString());
        Assert.Equal(["Custom VIP"], after.GetProperty("tags").EnumerateArray().Select(t => t.GetString()!).ToArray());
        Assert.Equal(3, after.GetProperty("images").GetArrayLength());

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var count = db.Products.Count(p => p.TeamId == teamId && p.Channel == CatalogChannel.Dropship);
            Assert.Equal(1, count);
        }
    }

    [Fact]
    public async Task Sync_dropship_endpoint_imports_existing_studio_products_and_blocks_accountant()
    {
        var handler = new RecordingHandler
        {
            Responder = _ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                {
                  "ok": true,
                  "products": [
                    {
                      "id": "p_bulk_1",
                      "source_site": "spypoint",
                      "source_product_id": "02362",
                      "source_url": "https://www.spypoint.com/us/en/products/trail-camera/flex-m-twin/02362.html",
                      "title": "FLEX-M-TWIN",
                      "brand": "SPYPOINT",
                      "price": 79.99,
                      "currency": "USD",
                      "images": ["https://pub-demo.r2.dev/images/cam1.jpg"],
                      "in_stock_count": 1,
                      "variant_count": 1,
                      "edits": { "ebayCategoryId": "52505" }
                    }
                  ]
                }
                """, Encoding.UTF8, "application/json"),
            },
        };

        using var factory = WithMockStudio(handler);
        var accountant = await AsUserAsync(factory, UserRole.Accountant);
        Assert.Equal(HttpStatusCode.Forbidden, (await accountant.PostAsync("/api/csv-studio/sync-dropship", null)).StatusCode);

        var employee = await AsUserAsync(factory, UserRole.Employee);
        var first = await employee.PostAsync("/api/csv-studio/sync-dropship", null);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var firstJson = await first.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1, firstJson.GetProperty("created").GetInt32());
        Assert.Equal(0, firstJson.GetProperty("updated").GetInt32());

        var second = await employee.PostAsync("/api/csv-studio/sync-dropship", null);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var secondJson = await second.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(0, secondJson.GetProperty("created").GetInt32());
        Assert.Equal(1, secondJson.GetProperty("updated").GetInt32());
    }

    [Fact]
    public async Task Ingest_extract_page_forwards_ai_studio_saved_key_headers_to_csv_studio()
    {
        var handler = new RecordingHandler();
        using var factory = WithMockStudio(handler);
        string plaintextKey;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var team = new Team { Id = Guid.NewGuid(), Name = "AI Bridge Team", IsActive = true };
            db.Teams.Add(team);
            var admin = new User
            {
                Id = Guid.NewGuid(),
                Email = $"{Guid.NewGuid():N}@test.local",
                DisplayName = "AI Admin",
                Role = UserRole.SystemAdmin,
                TeamId = team.Id,
                IsActive = true,
                PasswordHash = "unused",
            };
            db.Users.Add(admin);
            await db.SaveChangesAsync();

            var keyStore = scope.ServiceProvider.GetRequiredService<IAiKeyStore>();
            keyStore.Set(AiProviders.OpenAI, "sk-test-ai-studio-sync-key", DateTimeOffset.UtcNow);

            var apiKeys = scope.ServiceProvider.GetRequiredService<ApiKeyService>();
            plaintextKey = (await apiKeys.CreateAsync(admin, team.Id, "Amazon ext", CancellationToken.None)).Plaintext;
        }

        try
        {
            var client = factory.CreateClient();
            using var req = new HttpRequestMessage(HttpMethod.Post, "/api/ingest/extract-page")
            {
                Content = new StringContent("""{"url":"https://www.amazon.com/dp/B085TFF7M1","sourceSite":"amazon.com"}""", Encoding.UTF8, "application/json"),
            };
            req.Headers.TryAddWithoutValidation("Authorization", $"Bearer {plaintextKey}");
            var res = await client.SendAsync(req);
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            Assert.Single(handler.Requests);
            Assert.Equal("sk-test-ai-studio-sync-key", handler.Requests[0].Headers[CsvStudioOptions.AiKeyHeader]);
            Assert.False(string.IsNullOrWhiteSpace(handler.Requests[0].Headers[CsvStudioOptions.AiBaseUrlHeader]));
            Assert.False(string.IsNullOrWhiteSpace(handler.Requests[0].Headers[CsvStudioOptions.AiModelHeader]));
        }
        finally
        {
            using var cleanupScope = factory.Services.CreateScope();
            cleanupScope.ServiceProvider.GetRequiredService<IAiKeyStore>().Remove(AiProviders.OpenAI);
        }
    }

    [Fact]
    public async Task Ingest_extract_page_amazon_vnd_auto_tags_and_preserves_bulk_tags_on_resync()
    {
        var handler = new RecordingHandler
        {
            Responder = _ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                {
                  "ok": true,
                  "product": {
                    "id": "p_amz_c920",
                    "source_site": "amazon",
                    "source_product_id": "B085TFF7M1",
                    "source_url": "https://www.amazon.com/dp/B085TFF7M1",
                    "title": "Logitech C920x HD Pro PC Webcam",
                    "brand": "Logitech",
                    "breadcrumb": ["Electronics", "Computers & Accessories", "Webcams"],
                    "price": 2015246,
                    "currency": "VND",
                    "images": ["https://m.media-amazon.com/images/I/c920x.jpg"],
                    "specs": { "Brand": "Logitech" },
                    "in_stock_count": 1,
                    "variant_count": 1,
                    "edits": { "ebayCategoryId": "4616", "ebayCategoryName": "Webcams" }
                  }
                }
                """, Encoding.UTF8, "application/json"),
            },
        };

        using var factory = WithMockStudio(handler);
        string plaintextKey;
        var email = $"{Guid.NewGuid():N}@test.local";
        const string password = "AutoTagTestPassword123!";
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var team = new Team { Id = Guid.NewGuid(), Name = "Amazon Tag Team", IsActive = true };
            db.Teams.Add(team);
            var user = new User
            {
                Id = Guid.NewGuid(),
                Email = email,
                DisplayName = "Amazon Seller",
                Role = UserRole.Employee,
                TeamId = team.Id,
                IsActive = true,
            };
            user.PasswordHash = new PasswordHasher<User>().HashPassword(user, password);
            db.Users.Add(user);
            await db.SaveChangesAsync();

            var apiKeys = scope.ServiceProvider.GetRequiredService<ApiKeyService>();
            plaintextKey = (await apiKeys.CreateAsync(user, team.Id, "CSV Extension", CancellationToken.None)).Plaintext;
        }

        var client = factory.CreateClient();
        using var req1 = new HttpRequestMessage(HttpMethod.Post, "/api/ingest/extract-page")
        {
            Content = new StringContent("""{"url":"https://www.amazon.com/dp/B085TFF7M1"}""", Encoding.UTF8, "application/json"),
        };
        req1.Headers.TryAddWithoutValidation("Authorization", $"Bearer {plaintextKey}");
        var res1 = await client.SendAsync(req1);
        Assert.Equal(HttpStatusCode.OK, res1.StatusCode);
        var productId = (await res1.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("dropshipProductId").GetGuid();

        var jwt = await TestAuth.LoginAsync(client, email, password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);

        var created = await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}");
        Assert.Equal(["Webcams", "Logitech", "VND-Check"], created.GetProperty("tags").EnumerateArray().Select(t => t.GetString()!).ToArray());

        // Bulk-tag override without HasUserEdits must still survive re-crawl.
        var bulkRes = await client.PostAsJsonAsync("/api/products/bulk/tags", new
        {
            productIds = new[] { productId },
            add = new[] { "Hot Q4" },
            remove = new[] { "VND-Check" },
        });
        bulkRes.EnsureSuccessStatusCode();

        using var req2 = new HttpRequestMessage(HttpMethod.Post, "/api/ingest/extract-page")
        {
            Content = new StringContent("""{"url":"https://www.amazon.com/dp/B085TFF7M1"}""", Encoding.UTF8, "application/json"),
        };
        req2.Headers.TryAddWithoutValidation("Authorization", $"Bearer {plaintextKey}");
        (await client.SendAsync(req2)).EnsureSuccessStatusCode();

        var after = await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}");
        Assert.Equal(["Webcams", "Logitech", "Hot Q4"], after.GetProperty("tags").EnumerateArray().Select(t => t.GetString()!).ToArray());
    }

    [Fact]
    public async Task Resync_in_usd_clears_stale_currency_warning_tag_while_keeping_other_tags()
    {
        var call = 0;
        var handler = new RecordingHandler
        {
            Responder = _ =>
            {
                call++;
                var currency = call == 1 ? "VND" : "USD";
                var price = call == 1 ? "2015246" : "69.99";
                var body = $$"""
                {
                  "ok": true,
                  "product": {
                    "id": "p_amz_curr",
                    "source_site": "amazon",
                    "source_product_id": "B085CURR99",
                    "source_url": "https://www.amazon.com/dp/B085CURR99",
                    "title": "Logitech C920x HD Pro PC Webcam",
                    "brand": "Logitech",
                    "price": {{price}},
                    "currency": "{{currency}}",
                    "images": ["https://m.media-amazon.com/images/I/c920x.jpg"],
                    "in_stock_count": 1,
                    "variant_count": 1,
                    "edits": { "ebayCategoryId": "4616", "ebayCategoryName": "Webcams" }
                  }
                }
                """;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(body, Encoding.UTF8, "application/json"),
                };
            },
        };

        using var factory = WithMockStudio(handler);
        string plaintextKey;
        var email = $"{Guid.NewGuid():N}@test.local";
        const string password = "CurrTagTestPassword123!";
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var team = new Team { Id = Guid.NewGuid(), Name = "Currency Tag Team", IsActive = true };
            db.Teams.Add(team);
            var user = new User
            {
                Id = Guid.NewGuid(),
                Email = email,
                DisplayName = "Seller Curr",
                Role = UserRole.Employee,
                TeamId = team.Id,
                IsActive = true,
            };
            user.PasswordHash = new PasswordHasher<User>().HashPassword(user, password);
            db.Users.Add(user);
            await db.SaveChangesAsync();

            var apiKeys = scope.ServiceProvider.GetRequiredService<ApiKeyService>();
            plaintextKey = (await apiKeys.CreateAsync(user, team.Id, "CSV Extension", CancellationToken.None)).Plaintext;
        }

        var client = factory.CreateClient();
        using var req1 = new HttpRequestMessage(HttpMethod.Post, "/api/ingest/extract-page")
        {
            Content = new StringContent("""{"url":"https://www.amazon.com/dp/B085CURR99"}""", Encoding.UTF8, "application/json"),
        };
        req1.Headers.TryAddWithoutValidation("Authorization", $"Bearer {plaintextKey}");
        var productId = (await (await client.SendAsync(req1)).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("dropshipProductId").GetGuid();

        var jwt = await TestAuth.LoginAsync(client, email, password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        var vndProduct = await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}");
        Assert.Equal(["Webcams", "Logitech", "VND-Check"], vndProduct.GetProperty("tags").EnumerateArray().Select(t => t.GetString()!).ToArray());

        using var req2 = new HttpRequestMessage(HttpMethod.Post, "/api/ingest/extract-page")
        {
            Content = new StringContent("""{"url":"https://www.amazon.com/dp/B085CURR99"}""", Encoding.UTF8, "application/json"),
        };
        req2.Headers.TryAddWithoutValidation("Authorization", $"Bearer {plaintextKey}");
        (await client.SendAsync(req2)).EnsureSuccessStatusCode();

        var usdProduct = await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}");
        Assert.Equal(["Webcams", "Logitech"], usdProduct.GetProperty("tags").EnumerateArray().Select(t => t.GetString()!).ToArray());
    }

    [Fact]
    public async Task Ingest_extract_page_syncs_amazon_color_and_size_variants_into_product_variants_table()
    {
        var handler = new RecordingHandler
        {
            Responder = _ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                {
                  "ok": true,
                  "product": {
                    "id": "p_unicorn_mv",
                    "source_site": "amazon",
                    "source_product_id": "B09XJKF6JN",
                    "source_url": "https://www.amazon.com/dp/B09XJKF6JN",
                    "title": "Unicorn 3rd Birthday Shirt for Toddler Girls",
                    "brand": "Unordinary Toddler",
                    "price": 15.99,
                    "currency": "USD",
                    "images": ["https://pub-demo.r2.dev/images/mauve.jpg"],
                    "specs": { "Brand": "Unordinary Toddler", "Department": "Girls", "Color": "Mauve", "Size": "4T" },
                    "in_stock_count": 3,
                    "variant_count": 3,
                    "variants": [
                      { "options": { "Color": "Mauve", "Size": "3T" }, "price": 15.99, "currency": "USD", "in_stock": true, "sku": "B09XJK54DD", "image": "https://pub-demo.r2.dev/images/mauve.jpg" },
                      { "options": { "Color": "Mauve", "Size": "4T" }, "price": 15.99, "currency": "USD", "in_stock": true, "sku": "B09XJKF6JN", "image": "https://pub-demo.r2.dev/images/mauve.jpg" },
                      { "options": { "Color": "Pink", "Size": "4T" }, "price": 17.99, "currency": "USD", "in_stock": true, "sku": "B09XJK9X1S", "image": "https://pub-demo.r2.dev/images/pink.jpg" }
                    ],
                    "edits": { "ebayCategoryId": "260031", "ebayCategoryName": "Tops & T-Shirts" }
                  }
                }
                """, Encoding.UTF8, "application/json"),
            },
        };

        using var factory = WithMockStudio(handler);
        string plaintextKey;
        var email = $"{Guid.NewGuid():N}@test.local";
        const string password = "VariantSyncPassword123!";
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var team = new Team { Id = Guid.NewGuid(), Name = "Variant Sync Team", IsActive = true };
            db.Teams.Add(team);
            var user = new User
            {
                Id = Guid.NewGuid(),
                Email = email,
                DisplayName = "Seller Var",
                Role = UserRole.TeamAdmin,
                TeamId = team.Id,
                IsActive = true,
            };
            user.PasswordHash = new PasswordHasher<User>().HashPassword(user, password);
            db.Users.Add(user);
            await db.SaveChangesAsync();

            var apiKeys = scope.ServiceProvider.GetRequiredService<ApiKeyService>();
            plaintextKey = (await apiKeys.CreateAsync(user, team.Id, "CSV Extension", CancellationToken.None)).Plaintext;
        }

        var client = factory.CreateClient();
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/ingest/extract-page")
        {
            Content = new StringContent("""{"url":"https://www.amazon.com/dp/B09XJKF6JN"}""", Encoding.UTF8, "application/json"),
        };
        req.Headers.TryAddWithoutValidation("Authorization", $"Bearer {plaintextKey}");
        var res = await client.SendAsync(req);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var productId = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("dropshipProductId").GetGuid();

        var jwt = await TestAuth.LoginAsync(client, email, password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        var variants = await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}/variants");
        Assert.Equal(3, variants.GetArrayLength());
        Assert.Contains(variants.EnumerateArray(), v => v.GetProperty("color").GetString() == "Pink" && v.GetProperty("size").GetString() == "4T" && v.GetProperty("salePrice").GetDecimal() == 17.99m);
    }
}

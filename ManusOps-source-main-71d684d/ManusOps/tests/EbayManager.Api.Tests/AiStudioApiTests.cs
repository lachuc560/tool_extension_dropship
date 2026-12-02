using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Integrations.Ai;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

/// <summary>AI Studio AI1: 3 title dùng keyword nóng, mô tả HTML sạch do máy chủ dựng, chỉ lưu khi bấm "Dùng"; chọn dịch vụ + hạn mức.</summary>
public class AiStudioApiTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public AiStudioApiTests(CustomWebAppFactory factory) => _factory = factory;

    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement.Clone();

    [Fact]
    public async Task Titles_use_matching_hot_keywords_are_cleaned_to_80_chars_and_only_saved_as_a_suggestion()
    {
        await ResetAsync();
        var (client, _, productId, _) = await TestAuth.SeedListingContextAsync(_factory);
        await SeedKeywordsAsync(("steel widget", 80), ("acme steel widget", 60), ("kitchen widget holder", 90), ("dog leash", 99));
        var longTitle = "Acme Steel Widget " + string.Join(' ', Enumerable.Repeat("Organizer", 12));
        _factory.FakeAi.JsonHandler = (_, _) => Parse(JsonSerializer.Serialize(new
        {
            titles = new object[]
            {
                new { title = "Acme Steel Widget for Amazon Kitchen Use – Durable Rust Resistant Tool!!", angle = "keywords" },
                new { title = "STAINLESS Steel Widget Daily Kitchen Helper", angle = "use" },
                "x",
                new { title = longTitle, angle = "specs" }
            }
        }));

        var response = await client.PostAsync($"/api/ai-studio/products/{productId}/titles", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json);
        var options = body.GetProperty("options").EnumerateArray().ToList();
        Assert.Equal(3, options.Count);
        var first = options[0].GetProperty("title").GetString()!;
        Assert.DoesNotContain("Amazon", first);
        Assert.DoesNotContain("!", first);
        Assert.Equal("Stainless Steel Widget Daily Kitchen Helper", options[1].GetProperty("title").GetString());
        Assert.All(options, o => Assert.True(o.GetProperty("title").GetString()!.Length <= 80));
        Assert.Contains("steel widget", options[0].GetProperty("keywordsUsed").EnumerateArray().Select(k => k.GetString()));
        // Chỉ keyword khớp phần lớn từ với sản phẩm (không lấy "dog leash", "kitchen widget holder").
        Assert.Equal(["steel widget", "acme steel widget"], body.GetProperty("keywords").EnumerateArray().Select(k => k.GetProperty("keyword").GetString()).ToList());
        Assert.Contains(body.GetProperty("warnings").EnumerateArray(), w => w.GetString()!.Contains("nhà cung cấp"));
        Assert.Equal("DeepSeek", body.GetProperty("provider").GetString());
        Assert.Contains("steel widget", _factory.FakeAi.JsonCalls[^1].User);

        await using var scope = _factory.Services.CreateAsyncScope();
        var product = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Products.AsNoTracking().SingleAsync(p => p.Id == productId);
        Assert.Equal("Acme Steel Widget", product.Title); // chưa bấm "Dùng"
        Assert.NotNull(product.AiTitleOptionsJson);
        Assert.Null(product.AiSuggestedTitle); // không đè ô đề xuất lúc nhập kho (nút "Áp dụng AI" ở trang sản phẩm)

        var reopened = await client.GetFromJsonAsync<JsonElement>($"/api/ai-studio/products/{productId}", TestAuth.Json);
        Assert.Equal(3, reopened.GetProperty("titles").GetProperty("options").GetArrayLength());
    }

    [Fact]
    public async Task Description_is_built_by_the_server_from_plain_text_with_specs_from_item_specifics()
    {
        await ResetAsync();
        var (client, _, productId, _) = await TestAuth.SeedListingContextAsync(_factory);
        _factory.FakeAi.JsonHandler = (_, _) => Parse("""
            {"intro":"Sturdy <script>alert(1)</script> widget, same as on Amazon. Email me at seller@example.com","features":["Durable: steel body","durable: steel body","- Easy care: wipe clean","Fits 5 < 6 inch & more, 2019-2024 models"],"package":["1 x Widget"]}
            """);

        var response = await client.PostAsync($"/api/ai-studio/products/{productId}/description", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json);
        var html = body.GetProperty("html").GetString()!;
        Assert.DoesNotContain("<script", html);
        Assert.DoesNotContain("seller@example.com", html);
        Assert.Contains("<li>Easy care: wipe clean</li>", html);
        Assert.Contains("<li>Fits 5 &lt; 6 inch &amp; more, 2019-2024 models</li>", html); // escape + không xóa nhầm năm
        Assert.DoesNotContain("Amazon", html);
        Assert.Contains("<tr><th>Brand</th><td>Acme</td></tr>", html);
        Assert.Contains("<h3>Package Includes</h3><ul><li>1 x Widget</li></ul>", html);
        Assert.Equal(3, body.GetProperty("features").GetArrayLength());
        Assert.Contains(body.GetProperty("warnings").EnumerateArray(), w => w.GetString()!.Contains("email"));
        Assert.Contains(body.GetProperty("warnings").EnumerateArray(), w => w.GetString()!.Contains("nhà cung cấp"));

        await using var scope = _factory.Services.CreateAsyncScope();
        var product = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Products.AsNoTracking().SingleAsync(p => p.Id == productId);
        Assert.Equal("A steel widget for daily use.", product.Description);
        Assert.Null(product.AiSuggestedDescription);
        Assert.NotNull(product.AiDescriptionDraftJson);
    }

    [Fact]
    public async Task Apply_saves_the_chosen_title_and_description_and_rejects_titles_over_80()
    {
        await ResetAsync();
        var (client, _, productId, _) = await TestAuth.SeedListingContextAsync(_factory);

        var tooLong = await client.PostAsJsonAsync($"/api/ai-studio/products/{productId}/apply", new { title = new string('a', 81) });
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        var supplier = await client.PostAsJsonAsync($"/api/ai-studio/products/{productId}/apply", new { title = "Acme Widget same as Amazon" });
        Assert.Equal(HttpStatusCode.BadRequest, supplier.StatusCode);
        // Năm / dải model không bị coi là số điện thoại.
        (await client.PostAsJsonAsync($"/api/ai-studio/products/{productId}/apply", new { title = "Floor Mats for 2019-2024 Toyota RAV4 iPhone 15 14 13" })).EnsureSuccessStatusCode();

        var response = await client.PostAsJsonAsync($"/api/ai-studio/products/{productId}/apply", new
        {
            title = "  Acme Steel Widget   Kitchen Organizer ",
            description = new { intro = "A widget <b>for</b> kitchens.", features = new[] { "Strong: steel", "" }, package = Array.Empty<string>() }
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var product = await db.Products.AsNoTracking().SingleAsync(p => p.Id == productId);
        Assert.Equal("Acme Steel Widget Kitchen Organizer", product.Title);
        Assert.Equal("<p>A widget for kitchens.</p><h3>Features</h3><ul><li>Strong: steel</li></ul><h3>Specifications</h3><table><tr><th>Brand</th><td>Acme</td></tr><tr><th>Type</th><td>Widget</td></tr></table>",
            product.Description);
        Assert.True(product.HasUserEdits);
        Assert.NotNull(product.AiAppliedAt);
        Assert.True(await db.AuditLogs.AnyAsync(a => a.Action == "ai_studio.apply" && a.EntityId == productId.ToString()));
    }

    [Fact]
    public async Task Missing_key_and_daily_limit_stop_before_calling_the_model()
    {
        await ResetAsync();
        var (client, _, productId, _) = await TestAuth.SeedListingContextAsync(_factory);
        var calls = _factory.FakeAi.JsonCalls.Count;
        _factory.FakeAiTargets.Target = null;

        var noKey = await client.PostAsync($"/api/ai-studio/products/{productId}/titles", null);

        Assert.Equal(HttpStatusCode.BadRequest, noKey.StatusCode);
        var error = await noKey.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json);
        Assert.Equal("ai_not_configured", error.GetProperty("error").GetString());
        Assert.Contains("Cài đặt AI", error.GetProperty("message").GetString());

        _factory.FakeAiTargets.Target = FakeAiTextTargets.DeepSeek;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var settings = await db.GetAiStudioSettingsAsync(scope.ServiceProvider.GetRequiredService<IConfiguration>(), CancellationToken.None);
            settings.DailyTextLimit = 10;
            settings.TextCallsToday = 10;
            settings.TextCallsDate = DateOnly.FromDateTime(_factory.Clock.Now.UtcDateTime);
            await db.SaveChangesAsync();
        }

        var limited = await client.PostAsync($"/api/ai-studio/products/{productId}/description", null);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal(calls, _factory.FakeAi.JsonCalls.Count);
    }

    [Fact]
    public async Task Settings_choose_the_provider_and_model_and_never_return_keys()
    {
        await ResetAsync();
        var (client, _, _, _) = await TestAuth.SeedListingContextAsync(_factory);

        var current = await client.GetFromJsonAsync<JsonElement>("/api/ai-studio/settings", TestAuth.Json);
        Assert.Equal("DeepSeek", current.GetProperty("provider").GetString());
        Assert.Equal("deepseek-chat", current.GetProperty("effectiveModel").GetString());
        Assert.Equal(3, current.GetProperty("providers").GetArrayLength());

        var bad = await client.PutAsJsonAsync("/api/ai-studio/settings", new { provider = "OpenAI", model = "gpt 4o; drop", dailyLimit = 300 });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        var saved = await client.PutAsJsonAsync("/api/ai-studio/settings", new { provider = "openai", model = "gpt-4o-mini", dailyLimit = 300 });
        saved.EnsureSuccessStatusCode();
        var body = await saved.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json);
        Assert.Equal(("OpenAI", 300), (body.GetProperty("provider").GetString(), body.GetProperty("dailyLimit").GetInt32()));
    }

    [Fact]
    public async Task Admin_pastes_a_key_in_settings_it_is_checked_stored_encrypted_and_never_returned()
    {
        await ResetAsync();
        var (client, _, _, _) = await TestAuth.SeedListingContextAsync(_factory);
        var store = _factory.Services.GetRequiredService<IAiKeyStore>();
        store.Remove("DeepSeek");
        var key = "sk-" + "test0123456789abcdefABCDEF"; // ghép lúc chạy: bước quét secret khi đóng gói chặn chuỗi giống khóa thật

        var badFormat = await client.PutAsJsonAsync("/api/ai-studio/settings/keys/deepseek", new { apiKey = "sk-có dấu" });
        Assert.Equal(HttpStatusCode.BadRequest, badFormat.StatusCode);
        _factory.FakeAiKeyCheck.Result = AiKeyCheck.Rejected;
        var rejected = await client.PutAsJsonAsync("/api/ai-studio/settings/keys/deepseek", new { apiKey = key });
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.Null(store.Get("DeepSeek")); // dịch vụ từ chối → không lưu

        _factory.FakeAiKeyCheck.Result = AiKeyCheck.Valid;
        var saved = await client.PutAsJsonAsync("/api/ai-studio/settings/keys/deepseek", new { apiKey = $"  {key}\n" });

        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var raw = await saved.Content.ReadAsStringAsync();
        Assert.DoesNotContain(key, raw);
        var body = JsonDocument.Parse(raw).RootElement;
        Assert.Equal("valid", body.GetProperty("check").GetString());
        var deepseek = body.GetProperty("settings").GetProperty("providers").EnumerateArray().Single(p => p.GetProperty("id").GetString() == "DeepSeek");
        Assert.Equal((true, "app"), (deepseek.GetProperty("hasKey").GetBoolean(), deepseek.GetProperty("keySource").GetString()));
        Assert.Equal(("DeepSeek", key), _factory.FakeAiKeyCheck.Calls[^1]);
        Assert.Equal(key, store.Get("DeepSeek"));
        var file = await File.ReadAllTextAsync(_factory.AiKeysPath);
        Assert.DoesNotContain(key, file); // mã hóa trên đĩa
        if (!OperatingSystem.IsWindows()) Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(_factory.AiKeysPath));
        Assert.DoesNotContain(key, (await client.GetStringAsync("/api/ai-studio/settings")));
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var audit = await scope.ServiceProvider.GetRequiredService<AppDbContext>().AuditLogs.Where(a => a.Action == "ai_studio.key_saved").ToListAsync();
            Assert.NotEmpty(audit);
            Assert.All(audit, a => Assert.DoesNotContain(key, a.MetadataJson ?? ""));
        }

        // Khóa dán trong app được dùng khi resolve (trước .env).
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["DEEPSEEK_API_KEY"] = "env-key-not-used-0000000" }).Build();
        Assert.Equal(key, AiProviders.Resolve("DeepSeek", null, config, store)!.ApiKey);

        var removed = await client.DeleteAsync("/api/ai-studio/settings/keys/deepseek");
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        Assert.Null(store.Get("DeepSeek"));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync("/api/ai-studio/settings/keys/custom", new { apiKey = key })).StatusCode);
    }

    [Fact]
    public void Providers_resolve_endpoint_model_and_key_from_env()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["DEEPSEEK_API_KEY"] = "ds-key",
            ["AI_API_KEY"] = "custom-key",
            ["AI_TEXT_ENDPOINT"] = "https://llm.example/v1/chat/completions",
            ["AI_MODEL"] = "local-model"
        }).Build();

        Assert.Equal(new AiTextTarget("DeepSeek", "https://api.deepseek.com/chat/completions", "deepseek-chat", "ds-key"), AiProviders.Resolve("DeepSeek", null, config));
        Assert.Equal("deepseek-reasoner", AiProviders.Resolve("DeepSeek", " deepseek-reasoner ", config)!.Model);
        Assert.Equal(new AiTextTarget("Custom", "https://llm.example/v1/chat/completions", "local-model", "custom-key"), AiProviders.Resolve("Custom", null, config));
        Assert.Null(AiProviders.Resolve("OpenAI", null, config));
    }

    [Fact]
    public async Task Db_targets_follow_the_saved_provider_and_default_to_deepseek_or_the_legacy_custom_setup()
    {
        await ResetAsync();
        var keys = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["DEEPSEEK_API_KEY"] = "ds-key" }).Build();
        var legacy = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["AI_API_KEY"] = "custom-key", ["AI_TEXT_ENDPOINT"] = "https://llm.example/v1/chat/completions"
        }).Build();
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        Assert.Equal("DeepSeek", (await new DbAiTextTargets(db, keys).ResolveAsync(CancellationToken.None))!.Provider);
        Assert.Equal("Custom", (await new DbAiTextTargets(db, legacy).ResolveAsync(CancellationToken.None))!.Provider); // chưa lưu cài đặt: giữ AI_* cũ

        var settings = await db.GetAiStudioSettingsAsync(keys, CancellationToken.None);
        settings.TextProvider = "OpenAI";
        await db.SaveChangesAsync();
        Assert.Null(await new DbAiTextTargets(db, keys).ResolveAsync(CancellationToken.None)); // OpenAI chưa có khóa
    }

    [Fact]
    public async Task Http_client_sends_the_selected_provider_model_and_key()
    {
        var handler = new RecordingHandler("""{"choices":[{"message":{"content":"{\"titles\":[\"A\"]}"}}]}""");
        var config = new ConfigurationBuilder().Build();
        var client = new HttpAiTextClient(new HttpClient(handler), config, Microsoft.Extensions.Logging.Abstractions.NullLogger<HttpAiTextClient>.Instance,
            new FakeAiTextTargets());

        var json = await client.CompleteJsonAsync("system", "user", 0.7, CancellationToken.None);

        Assert.Equal("https://api.deepseek.com/chat/completions", handler.Uri!.ToString());
        Assert.Equal("Bearer test-key", handler.Authorization);
        using var sent = JsonDocument.Parse(handler.Body!);
        Assert.Equal(("deepseek-chat", 0.7), (sent.RootElement.GetProperty("model").GetString(), sent.RootElement.GetProperty("temperature").GetDouble()));
        Assert.Equal("json_object", sent.RootElement.GetProperty("response_format").GetProperty("type").GetString());
        Assert.Equal("A", json!.Value.GetProperty("titles")[0].GetString());
        Assert.Null(await new HttpAiTextClient(new HttpClient(handler), config, Microsoft.Extensions.Logging.Abstractions.NullLogger<HttpAiTextClient>.Instance,
            new FakeAiTextTargets { Target = null }).CompleteJsonAsync("s", "u", 0.2, CancellationToken.None));
    }

    private sealed class RecordingHandler(string response) : HttpMessageHandler
    {
        public Uri? Uri { get; private set; }
        public string? Authorization { get; private set; }
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Uri = request.RequestUri;
            Authorization = request.Headers.Authorization?.ToString();
            Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(response) };
        }
    }

    private async Task SeedKeywordsAsync(params (string Keyword, int Score)[] keywords)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.ResearchKeywords.RemoveRange(db.ResearchKeywords);
        foreach (var (keyword, score) in keywords)
        {
            db.ResearchKeywords.Add(new ResearchKeyword { Id = Guid.NewGuid(), Keyword = keyword, Score = score, Heat = ResearchHeat.Hot, NextRunAt = _factory.Clock.Now });
        }

        await db.SaveChangesAsync();
    }

    private async Task ResetAsync()
    {
        _factory.FakeAiTargets.Target = FakeAiTextTargets.DeepSeek;
        _factory.FakeAi.JsonHandler = null;
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.AiStudioSettings.RemoveRange(db.AiStudioSettings);
        await db.SaveChangesAsync();
    }
}

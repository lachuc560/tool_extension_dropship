using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Features.AiStudio;
using EbayManager.Api.Integrations.Ai;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

/// <summary>AI Studio AI3: AI viết title + mô tả hàng loạt (lô chạy nền, hạn mức, hủy) và "Dùng tất cả đã chọn".</summary>
public class AiStudioBatchTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public AiStudioBatchTests(CustomWebAppFactory factory) => _factory = factory;

    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private void ScriptAi() => _factory.FakeAi.JsonHandler = (system, _) => system.Contains("\"titles\"", StringComparison.Ordinal)
        ? Parse("""{"titles":[{"title":"Acme Steel Widget Kitchen Organizer Rust Resistant","angle":"keywords"},{"title":"Steel Widget for Daily Kitchen Use","angle":"use"}]}""")
        : Parse("""{"intro":"A sturdy steel widget.","features":["Durable: steel body"],"package":[]}""");

    private async Task<(HttpClient Client, Guid First, Guid Second)> SeedAsync(int limit = 500, int used = 0)
    {
        _factory.FakeAiTargets.Target = FakeAiTextTargets.DeepSeek;
        ScriptAi();
        var (client, _, first, _) = await TestAuth.SeedListingContextAsync(_factory);
        var (_, _, second, _) = await TestAuth.SeedListingContextAsync(_factory);
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.AiStudioSettings.RemoveRange(db.AiStudioSettings);
        await db.SaveChangesAsync();
        var settings = await db.GetAiStudioSettingsAsync(scope.ServiceProvider.GetRequiredService<IConfiguration>(), CancellationToken.None);
        settings.DailyTextLimit = limit;
        settings.TextCallsToday = used;
        settings.TextCallsDate = DateOnly.FromDateTime(_factory.Clock.Now.UtcDateTime);
        await db.SaveChangesAsync();
        return (client, first, second);
    }

    private async Task RunJobAsync(Guid batchId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var job = scope.ServiceProvider.GetRequiredService<AiStudioBatchJob>();
        job.Delay = TimeSpan.Zero;
        await job.Execute(batchId, CancellationToken.None);
    }

    [Fact]
    public async Task Batch_writes_suggestions_for_every_product_and_bulk_apply_saves_only_the_kept_rows()
    {
        var (client, first, second) = await SeedAsync();

        var started = await client.PostAsJsonAsync("/api/ai-studio/batches", new { productIds = new[] { first, second, first } });

        started.EnsureSuccessStatusCode();
        var batch = await started.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json);
        Assert.Equal(("Queued", 2), (batch.GetProperty("status").GetString(), batch.GetProperty("total").GetInt32()));
        var batchId = batch.GetProperty("id").GetGuid();

        await RunJobAsync(batchId);

        var done = await client.GetFromJsonAsync<JsonElement>($"/api/ai-studio/batches/{batchId}", TestAuth.Json);
        Assert.Equal(("Done", 2, 0), (done.GetProperty("status").GetString(), done.GetProperty("done").GetInt32(), done.GetProperty("failed").GetInt32()));
        // Đồng hồ test đứng yên → các lô cùng giờ tạo; chỉ kiểm lô gần nhất có trả về.
        Assert.Equal(JsonValueKind.Object, (await client.GetFromJsonAsync<JsonElement>("/api/ai-studio/batches/latest", TestAuth.Json)).ValueKind);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var products = await db.Products.AsNoTracking().Where(p => p.Id == first || p.Id == second).ToListAsync();
            Assert.All(products, p => Assert.True(p.AiTitleOptionsJson is not null && p.AiDescriptionDraftJson is not null && p.Title == "Acme Steel Widget"));
            Assert.Equal(4, (await db.AiStudioSettings.SingleAsync()).TextCallsToday); // 2 sản phẩm × (title + mô tả)
        }

        var applied = await client.PostAsJsonAsync("/api/ai-studio/apply-bulk", new
        {
            items = new object[]
            {
                new { productId = first, title = "Acme Steel Widget Kitchen Organizer", description = true },
                new { productId = second, title = new string('x', 81), description = false }
            }
        });

        var result = await applied.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json);
        Assert.Equal(1, result.GetProperty("applied").GetInt32());
        Assert.Equal(second, result.GetProperty("errors")[0].GetProperty("productId").GetGuid());
        await using var check = _factory.Services.CreateAsyncScope();
        var data = check.ServiceProvider.GetRequiredService<AppDbContext>();
        var kept = await data.Products.AsNoTracking().SingleAsync(p => p.Id == first);
        Assert.Equal("Acme Steel Widget Kitchen Organizer", kept.Title);
        Assert.Contains("<li>Durable: steel body</li>", kept.Description);
        Assert.Equal("Acme Steel Widget", (await data.Products.AsNoTracking().SingleAsync(p => p.Id == second)).Title);
    }

    [Fact]
    public async Task Batch_checks_the_quota_up_front_and_stops_cleanly_when_it_runs_out()
    {
        var (client, first, second) = await SeedAsync(limit: 10, used: 7);
        var refused = await client.PostAsJsonAsync("/api/ai-studio/batches", new { productIds = new[] { first, second } });
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode); // cần 4, còn 3

        var titlesOnly = await client.PostAsJsonAsync("/api/ai-studio/batches", new { productIds = new[] { first, second }, descriptions = false });
        var batchId = (await titlesOnly.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json)).GetProperty("id").GetGuid();
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            (await db.AiStudioSettings.SingleAsync()).TextCallsToday = 10; // việc khác dùng hết hạn mức trước khi lô chạy
            await db.SaveChangesAsync();
        }

        await RunJobAsync(batchId);

        var done = await client.GetFromJsonAsync<JsonElement>($"/api/ai-studio/batches/{batchId}", TestAuth.Json);
        Assert.Equal(("Done", 0, 2), (done.GetProperty("status").GetString(), done.GetProperty("done").GetInt32(), done.GetProperty("failed").GetInt32()));
        Assert.All(done.GetProperty("items").EnumerateArray(), i => Assert.Contains("Hết hạn mức", i.GetProperty("error").GetString()));
    }

    [Fact]
    public async Task Canceled_batch_does_not_call_the_model_and_missing_key_is_refused()
    {
        var (client, first, second) = await SeedAsync();
        var calls = _factory.FakeAi.JsonCalls.Count;
        var batchId = (await (await client.PostAsJsonAsync("/api/ai-studio/batches", new { productIds = new[] { first, second } }))
            .Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json)).GetProperty("id").GetGuid();
        Assert.Equal("Canceled", (await (await client.PostAsync($"/api/ai-studio/batches/{batchId}/cancel", null)).Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json)).GetProperty("status").GetString());

        await RunJobAsync(batchId);

        Assert.Equal(calls, _factory.FakeAi.JsonCalls.Count);
        _factory.FakeAiTargets.Target = null;
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/ai-studio/batches", new { productIds = new[] { first } })).StatusCode);
        _factory.FakeAiTargets.Target = FakeAiTextTargets.DeepSeek;
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/ai-studio/batches", new { productIds = Enumerable.Range(0, 51).Select(_ => Guid.NewGuid()) })).StatusCode);
    }
}

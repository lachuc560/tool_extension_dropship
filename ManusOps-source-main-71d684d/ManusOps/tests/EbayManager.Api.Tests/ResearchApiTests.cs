using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Trending;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

/// <summary>Trending phần 2: API trang "Nên bán ngay" + tab Keyword / Seller — xếp hạng, đang lên, sự kiện, biểu đồ ngày, quyền thao tác.</summary>
public class ResearchApiTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public ResearchApiTests(CustomWebAppFactory factory) => _factory = factory;

    private DateTimeOffset Now => _factory.Clock.Now;

    [Fact]
    public async Task Overview_ranks_recent_keywords_and_open_products_with_rising_events_and_30_days()
    {
        var (admin, _, _) = await AdminAsync();
        await ResetAsync();
        var eventDate = DateOnly.FromDateTime(Now.UtcDateTime).AddDays(20);
        await SeedAsync(db =>
        {
            db.ResearchKeywords.AddRange(
                Keyword("kw hot", 85, ResearchHeat.Hot, Now.AddDays(-1), zikSales: 1300, zikPrevious: 900),
                Keyword("kw warm", 55, ResearchHeat.Warm, Now.AddDays(-2)),
                Keyword("kw stale", 90, ResearchHeat.Hot, Now.AddDays(-40)),
                Keyword("pumpkin lights", 72, ResearchHeat.Hot, Now.AddDays(-1), source: ResearchKeywordSource.ZikEvent, detail: $"Halloween ({eventDate:dd/MM})"));
            db.TrendingItems.AddRange(
                Item("410000000001", 90, TrendingStatus.New, Now),
                Item("410000000002", 95, TrendingStatus.Dismissed, Now),
                Item("410000000003", 80, TrendingStatus.Shortlisted, Now, sales: 20, previous: 10),
                Item("410000000004", 99, TrendingStatus.New, Now.AddDays(-40)));
            db.ResearchDailyStats.Add(new ResearchDailyStat { Day = DateOnly.FromDateTime(Now.UtcDateTime), HotKeywords = 3, UpdatedAt = Now });
            db.ResearchRuns.AddRange(Enumerable.Range(0, 12).Select(_ => new ResearchRun
            {
                Id = Guid.NewGuid(), Source = ResearchRunSource.ZikKeyword, RanAt = Now, Day = DateOnly.FromDateTime(Now.UtcDateTime), ItemsCreated = 1
            }));
        });

        var overview = await admin.GetFromJsonAsync<JsonElement>("/api/trending/research/overview", TestAuth.Json);

        Assert.Equal(["kw hot", "pumpkin lights", "kw warm"], Names(overview.GetProperty("topKeywords"), "keyword"));
        Assert.Equal(["410000000001", "410000000003"], Names(overview.GetProperty("topProducts"), "ebayItemId"));
        Assert.Equal(["kw hot"], Names(overview.GetProperty("risingKeywords"), "keyword"));
        Assert.Equal(["410000000003"], Names(overview.GetProperty("risingProducts"), "ebayItemId"));
        var halloween = overview.GetProperty("events")[0];
        Assert.Equal("Halloween", halloween.GetProperty("name").GetString());
        Assert.Equal(eventDate.ToString("yyyy-MM-dd"), halloween.GetProperty("date").GetString());
        var days = overview.GetProperty("days");
        Assert.Equal(30, days.GetArrayLength());
        Assert.Equal(12, days[29].GetProperty("keywordRuns").GetInt32());
        Assert.Equal(12, days[29].GetProperty("itemsCreated").GetInt32());
        Assert.Equal(3, days[29].GetProperty("hotKeywords").GetInt32());
        Assert.Equal(3, overview.GetProperty("kpis").GetProperty("hotKeywords").GetInt32());
        Assert.True(overview.GetProperty("canReview").GetBoolean());
        Assert.True(overview.GetProperty("engine").GetProperty("enabled").GetBoolean());
    }

    [Fact]
    public async Task Keywords_can_be_listed_added_run_and_reviewed_by_the_right_roles()
    {
        var (admin, teamId, adminId) = await AdminAsync();
        await ResetAsync();
        var hotId = Guid.NewGuid();
        await SeedAsync(db =>
        {
            var hot = Keyword("led strip lights", 81, ResearchHeat.Hot, Now.AddDays(-1));
            hot.Id = hotId;
            db.ResearchKeywords.AddRange(hot, Keyword("sherpa blanket", 45, ResearchHeat.Warm, Now.AddDays(-1)));
            db.ResearchRuns.Add(new ResearchRun { Id = Guid.NewGuid(), Source = ResearchRunSource.ZikKeyword, KeywordId = hotId, RanAt = Now.AddDays(-1), Sales = 700, Score = 81 });
            db.TrendingItems.Add(Item("420000000001", 77, TrendingStatus.New, Now, keywordId: hotId));
        });
        var employee = await UserClientAsync(admin, teamId, "Employee");
        var reviewer = await UserClientAsync(admin, teamId, "Employee", canReview: true);
        var accountant = await UserClientAsync(admin, teamId, "Accountant");

        Assert.Equal(HttpStatusCode.Forbidden, (await reviewer.Client.GetAsync("/api/trending/research/keywords")).StatusCode);
        var hotOnly = await admin.GetFromJsonAsync<JsonElement>("/api/trending/research/keywords?heat=Hot", TestAuth.Json);
        Assert.Equal(["led strip lights"], Names(hotOnly.GetProperty("items"), "keyword"));
        Assert.Equal((1, 1), (hotOnly.GetProperty("counts").GetProperty("hot").GetInt32(), hotOnly.GetProperty("counts").GetProperty("warm").GetInt32()));

        var detail = await admin.GetFromJsonAsync<JsonElement>($"/api/trending/research/keywords/{hotId}", TestAuth.Json);
        Assert.Equal(700, detail.GetProperty("runs")[0].GetProperty("sales").GetInt32());
        Assert.Equal("420000000001", detail.GetProperty("topItems")[0].GetProperty("ebayItemId").GetString());

        var added = await admin.PostAsJsonAsync("/api/trending/research/keywords", new { text = "Packing Cubes Set\nled strip lights\n12345" });
        added.EnsureSuccessStatusCode();
        var addResult = await added.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal((1, 1, 1), (addResult.GetProperty("added").GetInt32(), addResult.GetProperty("existing").GetInt32(), addResult.GetProperty("invalid").GetInt32()));

        var run = await admin.PostAsJsonAsync($"/api/trending/research/keywords/{hotId}/run", new { terapeak = true });
        Assert.Equal(HttpStatusCode.Accepted, run.StatusCode);
        Assert.True((await run.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("terapeakQueued").GetBoolean());

        Assert.Equal(HttpStatusCode.Forbidden, (await employee.Client.PostAsJsonAsync("/api/trending/research/keywords/status", new { ids = new[] { hotId }, status = "Paused" })).StatusCode);
        (await admin.PostAsJsonAsync("/api/trending/research/keywords/status", new { ids = new[] { hotId }, status = "Paused" })).EnsureSuccessStatusCode();
        // Nhân viên thường không bật lại keyword đã tạm dừng bằng "Quét ngay".
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.Client.PostAsJsonAsync($"/api/trending/research/keywords/{hotId}/run", new { terapeak = false })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await accountant.Client.GetAsync("/api/trending/research/overview")).StatusCode);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var keyword = await db.ResearchKeywords.SingleAsync(k => k.Id == hotId);
        Assert.Equal((ResearchStatus.Paused, 100), (keyword.Status, keyword.Priority));
        Assert.True(await db.AgentTasks.AnyAsync(t => t.KeywordId == hotId && t.Type == AgentTaskType.Terapeak && t.RequestedByUserId == adminId));
        var manual = await db.ResearchKeywords.SingleAsync(k => k.Keyword == "packing cubes set");
        Assert.Equal((ResearchKeywordSource.Manual, adminId), (manual.Source, manual.CreatedByUserId));
    }

    [Fact]
    public async Task Settings_are_system_admin_only_and_validated_and_sellers_can_be_added()
    {
        var (admin, teamId, _) = await AdminAsync();
        await ResetAsync();
        var employee = await UserClientAsync(admin, teamId, "Employee");
        var valid = new { enabled = true, intervalSeconds = 30, dailyCap = 2000, minItemSales = 15, minPrice = 12m, maxPrice = 90m, agentKeywordsNeedReview = true };

        Assert.Equal(HttpStatusCode.Forbidden, (await employee.Client.PutAsJsonAsync("/api/trending/research/settings", valid)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync("/api/trending/research/settings", valid with { intervalSeconds = 2 })).StatusCode);
        (await admin.PutAsJsonAsync("/api/trending/research/settings", valid)).EnsureSuccessStatusCode();
        var settings = await admin.GetFromJsonAsync<JsonElement>("/api/trending/research/settings", TestAuth.Json);
        Assert.Equal((30, 2000, true), (settings.GetProperty("intervalSeconds").GetInt32(), settings.GetProperty("dailyCap").GetInt32(), settings.GetProperty("agentKeywordsNeedReview").GetBoolean()));

        var sellers = await admin.PostAsJsonAsync("/api/trending/research/sellers", new { text = "@GreatStar_Official_Store\nbad seller name!" });
        sellers.EnsureSuccessStatusCode();
        var result = await sellers.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal((1, 1), (result.GetProperty("added").GetInt32(), result.GetProperty("invalid").GetInt32()));
        var list = await admin.GetFromJsonAsync<JsonElement>("/api/trending/research/sellers", TestAuth.Json);
        Assert.Equal("greatstar_official_store", list.GetProperty("items")[0].GetProperty("sellerName").GetString());
    }

    private static string[] Names(JsonElement array, string property) =>
        array.EnumerateArray().Select(x => x.GetProperty(property).GetString()!).ToArray();

    private ResearchKeyword Keyword(string keyword, int score, ResearchHeat heat, DateTimeOffset lastRun, int? zikSales = null, int? zikPrevious = null,
        ResearchKeywordSource source = ResearchKeywordSource.Manual, string? detail = null) => new()
    {
        Id = Guid.NewGuid(),
        Keyword = keyword,
        Source = source,
        SourceDetail = detail,
        Score = score,
        Heat = heat,
        LastRunAt = lastRun,
        NextRunAt = lastRun.AddDays(2),
        ZikSales = zikSales,
        ZikPreviousSales = zikPrevious,
        HotSince = heat == ResearchHeat.Hot ? lastRun : null,
        CreatedAt = lastRun.AddDays(-1)
    };

    private static TrendingItem Item(string ebayId, int score, TrendingStatus status, DateTimeOffset lastSeen, int sales = 50, int? previous = null, Guid? keywordId = null) => new()
    {
        Id = Guid.NewGuid(),
        Supplier = TrendingSupplier.Unknown,
        EbayItemId = ebayId,
        EbayUrl = $"https://www.ebay.com/itm/{ebayId}",
        EbayTitle = $"Item {ebayId}",
        EbayPrice = 25m,
        Sales = sales,
        PreviousSales = previous,
        Score = score,
        Status = status,
        Origin = TrendingOrigin.ZikKeyword,
        ResearchKeywordId = keywordId,
        FirstSeenAt = lastSeen.AddDays(-1),
        LastSeenAt = lastSeen
    };

    private async Task SeedAsync(Action<AppDbContext> seed)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        seed(db);
        await db.SaveChangesAsync();
    }

    private async Task ResetAsync()
    {
        _factory.FakeZik.Reset();
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.ResearchKeywords.RemoveRange(db.ResearchKeywords);
        db.ResearchSellers.RemoveRange(db.ResearchSellers);
        db.ResearchRuns.RemoveRange(db.ResearchRuns);
        db.ResearchDailyStats.RemoveRange(db.ResearchDailyStats);
        db.AgentTasks.RemoveRange(db.AgentTasks);
        db.TrendingItems.RemoveRange(db.TrendingItems);
        db.ZikConnections.RemoveRange(db.ZikConnections);
        await db.SaveChangesAsync();
    }

    private async Task<(HttpClient Client, Guid TeamId, Guid UserId)> AdminAsync()
    {
        var client = _factory.CreateClient();
        var token = await TestAuth.LoginAsync(client, CustomWebAppFactory.AdminEmail, CustomWebAppFactory.AdminPassword);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var teams = await client.GetFromJsonAsync<JsonElement>("/api/teams");
        var me = await client.GetFromJsonAsync<JsonElement>("/api/auth/me");
        return (client, teams[0].GetProperty("id").GetGuid(), me.GetProperty("id").GetGuid());
    }

    private async Task<(HttpClient Client, Guid UserId)> UserClientAsync(HttpClient admin, Guid teamId, string role, bool canReview = false)
    {
        var email = $"{role.ToLowerInvariant()}-{Guid.NewGuid():N}@test.local";
        const string password = "ResearchRole123!";
        var created = await admin.PostAsJsonAsync("/api/users", new { email, password, displayName = role, role, teamId });
        created.EnsureSuccessStatusCode();
        var userId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        if (canReview)
        {
            var updated = await admin.PutAsJsonAsync($"/api/users/{userId}", new { canReviewAgentProposals = true });
            updated.EnsureSuccessStatusCode();
            Assert.True((await updated.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("canReviewAgentProposals").GetBoolean());
        }

        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await TestAuth.LoginAsync(client, email, password));
        return (client, userId);
    }
}

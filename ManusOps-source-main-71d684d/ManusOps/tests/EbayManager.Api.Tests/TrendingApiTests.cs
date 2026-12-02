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

/// <summary>Trending ZIK phần 1: API /api/trending — lọc, sắp, đếm theo trạng thái, đổi trạng thái, quyền, cài đặt tự quét.</summary>
public class TrendingApiTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public TrendingApiTests(CustomWebAppFactory factory) => _factory = factory;

    [Fact]
    public async Task List_filters_sorts_pages_and_counts_by_status()
    {
        var (admin, _) = await AdminAsync();
        var tag = $"Q{Guid.NewGuid():N}"[..8];
        await SeedAsync(
            Item(tag, "Kettle", sales: 40, profit: 6m, supplierPrice: 25m),
            Item(tag, "Lamp", sales: 12, profit: 2m, supplierPrice: 80m),
            Item(tag, "Rug", sales: null, profit: 9m, supplierPrice: 15m, status: TrendingStatus.Dismissed),
            Item(tag, "Desk fan", sales: 5, profit: 1m, supplierPrice: 18m, status: TrendingStatus.Shortlisted));

        var all = await admin.GetFromJsonAsync<JsonElement>($"/api/trending?search={tag}&sort=sales&dir=desc", TestAuth.Json);
        Assert.Equal(4, all.GetProperty("total").GetInt32());
        // Thiếu số bán xếp cuối dù đang sắp giảm dần.
        Assert.Equal(["Kettle", "Lamp", "Desk fan", "Rug"], Titles(all, tag));
        var counts = all.GetProperty("counts");
        Assert.Equal((2, 1, 1, 0), (counts.GetProperty("new").GetInt32(), counts.GetProperty("shortlisted").GetInt32(), counts.GetProperty("dismissed").GetInt32(), counts.GetProperty("imported").GetInt32()));

        var fresh = await admin.GetFromJsonAsync<JsonElement>($"/api/trending?search={tag}&status=New&minSales=10&maxPrice=50", TestAuth.Json);
        Assert.Equal(["Kettle"], Titles(fresh, tag));
        // Số đếm tab vẫn tính theo bộ lọc khác trạng thái.
        Assert.Equal(1, fresh.GetProperty("counts").GetProperty("new").GetInt32());

        var paged = await admin.GetFromJsonAsync<JsonElement>($"/api/trending?search={tag}&sort=profit&dir=desc&page=2&pageSize=10", TestAuth.Json);
        Assert.Equal(0, paged.GetProperty("items").GetArrayLength());
        Assert.Equal(4, paged.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Search_matches_asin_and_titles()
    {
        var (admin, _) = await AdminAsync();
        var tag = $"S{Guid.NewGuid():N}"[..8];
        var item = Item(tag, "Rogaine", sales: 42, profit: 4m, supplierPrice: 29.97m);
        item.SupplierItemId = $"B0{Guid.NewGuid():N}"[..10].ToUpperInvariant();
        await SeedAsync(item);

        var byAsin = await admin.GetFromJsonAsync<JsonElement>($"/api/trending?search={item.SupplierItemId.ToLowerInvariant()}", TestAuth.Json);
        Assert.Equal(item.Id, byAsin.GetProperty("items")[0].GetProperty("id").GetGuid());
        var byTitle = await admin.GetFromJsonAsync<JsonElement>($"/api/trending?search={tag.ToLowerInvariant()} rogaine", TestAuth.Json);
        Assert.Equal(1, byTitle.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Status_changes_single_and_bulk_with_audit_but_never_to_imported()
    {
        var (admin, _) = await AdminAsync();
        var tag = $"T{Guid.NewGuid():N}"[..8];
        var a = Item(tag, "A", 1, 1m, 1m);
        var b = Item(tag, "B", 1, 1m, 1m);
        var imported = Item(tag, "C", 1, 1m, 1m, status: TrendingStatus.Imported);
        await SeedAsync(a, b, imported);

        var patched = await admin.PatchAsJsonAsync($"/api/trending/{a.Id}", new { status = "Shortlisted" });
        patched.EnsureSuccessStatusCode();
        Assert.Equal("Shortlisted", (await patched.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PatchAsJsonAsync($"/api/trending/{a.Id}", new { status = "Imported" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PatchAsJsonAsync($"/api/trending/{imported.Id}", new { status = "Dismissed" })).StatusCode);

        var bulk = await admin.PostAsJsonAsync("/api/trending/status", new { ids = new[] { a.Id, b.Id, imported.Id }, status = "Dismissed" });
        bulk.EnsureSuccessStatusCode();
        var result = await bulk.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal((2, 1), (result.GetProperty("updated").GetInt32(), result.GetProperty("skipped").GetInt32()));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(TrendingStatus.Dismissed, (await db.TrendingItems.SingleAsync(x => x.Id == b.Id)).Status);
        Assert.Equal(TrendingStatus.Imported, (await db.TrendingItems.SingleAsync(x => x.Id == imported.Id)).Status);
        Assert.True(await db.AuditLogs.CountAsync(x => x.Action == "trending.status") >= 2);
    }

    [Fact]
    public async Task Global_research_is_restricted_to_system_administrators()
    {
        var (admin, teamId) = await AdminAsync();
        var tag = $"R{Guid.NewGuid():N}"[..8];
        var item = Item(tag, "Role item", 3, 1m, 5m);
        await SeedAsync(item);
        var accountant = await UserClientAsync(admin, teamId, "Accountant");
        var employee = await UserClientAsync(admin, teamId, "Employee");

        Assert.Equal(HttpStatusCode.Forbidden, (await accountant.GetAsync("/api/trending")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await accountant.GetAsync("/api/trending/zik")).StatusCode);

        var teamAdmin = await UserClientAsync(admin, teamId, "TeamAdmin");
        Assert.Equal(HttpStatusCode.Forbidden, (await teamAdmin.GetAsync("/api/trending")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.GetAsync("/api/trending")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.PatchAsJsonAsync($"/api/trending/{item.Id}", new { status = "Shortlisted" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.PostAsync("/api/trending/zik/sync", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.PostAsync("/api/trending/zik/scan", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.PutAsJsonAsync("/api/trending/zik/settings", ValidSettings())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.GetAsync("/api/trending/zik")).StatusCode);
    }

    [Fact]
    public async Task Zik_status_settings_and_sync_throttle()
    {
        var (admin, _) = await AdminAsync();
        _factory.FakeZik.Reset();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.ZikConnections.RemoveRange(db.ZikConnections);
            await db.SaveChangesAsync();
        }

        var status = await admin.GetFromJsonAsync<JsonElement>("/api/trending/zik", TestAuth.Json);
        Assert.True(status.GetProperty("configured").GetBoolean());
        Assert.False(status.GetProperty("connected").GetBoolean());
        Assert.Equal("ManusOps Amazon", status.GetProperty("settings").GetProperty("filters").GetProperty("name").GetString());
        Assert.Equal(15m, status.GetProperty("settings").GetProperty("filters").GetProperty("priceFrom").GetDecimal());
        Assert.True(status.GetProperty("canEditSettings").GetBoolean());

        var bad = await admin.PutAsJsonAsync("/api/trending/zik/settings", ValidSettings() with { EveryDays = 0 });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        var saved = await admin.PutAsJsonAsync("/api/trending/zik/settings", ValidSettings());
        saved.EnsureSuccessStatusCode();
        var after = await admin.GetFromJsonAsync<JsonElement>("/api/trending/zik", TestAuth.Json);
        Assert.Equal(5, after.GetProperty("settings").GetProperty("everyDays").GetInt32());
        Assert.Equal(25m, after.GetProperty("settings").GetProperty("filters").GetProperty("priceFrom").GetDecimal());

        Assert.Equal(HttpStatusCode.Accepted, (await admin.PostAsync("/api/trending/zik/sync", null)).StatusCode);
        Assert.Equal((HttpStatusCode)429, (await admin.PostAsync("/api/trending/zik/sync", null)).StatusCode);

        _factory.FakeZik.Configured = false;
        var unconfigured = await admin.GetFromJsonAsync<JsonElement>("/api/trending/zik", TestAuth.Json);
        Assert.False(unconfigured.GetProperty("configured").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync("/api/trending/zik/scan", null)).StatusCode);
        _factory.FakeZik.Configured = true;
    }

    [Fact]
    public async Task Yielded_session_blocks_sync_and_scan_until_admin_reclaims()
    {
        var (admin, _) = await AdminAsync();
        _factory.FakeZik.Reset();
        var until = _factory.Clock.Now.AddHours(3);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.ZikConnections.RemoveRange(db.ZikConnections);
            await db.SaveChangesAsync();
            var connection = await db.GetZikConnectionAsync(CancellationToken.None);
            connection.SessionTakenAt = _factory.Clock.Now;
            connection.SessionYieldUntil = until;
            await db.SaveChangesAsync();
        }

        var status = await admin.GetFromJsonAsync<JsonElement>("/api/trending/zik", TestAuth.Json);
        Assert.Equal(until, status.GetProperty("sessionYieldUntil").GetDateTimeOffset());
        var overview = await admin.GetFromJsonAsync<JsonElement>("/api/trending/research/overview", TestAuth.Json);
        Assert.Equal(until, overview.GetProperty("engine").GetProperty("yieldUntil").GetDateTimeOffset());

        foreach (var path in new[] { "/api/trending/zik/sync", "/api/trending/zik/scan" })
        {
            var refused = await admin.PostAsync(path, null);
            Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
            var body = await refused.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json);
            Assert.Equal("zik_yielded", body.GetProperty("error").GetString());
            Assert.Contains("Lấy lại phiên ngay", body.GetProperty("message").GetString());
        }
        Assert.Equal(0, _factory.FakeZik.EnsureSessionCalls);

        (await admin.PostAsync("/api/trending/zik/reconnect", null)).EnsureSuccessStatusCode();
        Assert.Equal(1, _factory.FakeZik.EnsureSessionCalls);
        var after = await admin.GetFromJsonAsync<JsonElement>("/api/trending/zik", TestAuth.Json);
        Assert.Equal(JsonValueKind.Null, after.GetProperty("sessionYieldUntil").ValueKind);
        Assert.NotEqual(JsonValueKind.Null, after.GetProperty("sessionTakenAt").ValueKind);
    }

    private static SettingsPayload ValidSettings() =>
        new(true, 5, 2, new FiltersPayload("Amazon giữa", 30, 25m, 150m, 8, 2, 100));

    private sealed record FiltersPayload(string Name, int SaleRange, decimal PriceFrom, decimal PriceTo, int SalesFrom, int CompetitionFrom, int NumberOfProducts);
    private sealed record SettingsPayload(bool Enabled, int EveryDays, int Reserve, FiltersPayload Filters);

    private static string[] Titles(JsonElement page, string tag) =>
        page.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("ebayTitle").GetString()!.Replace($"{tag} ", "")).ToArray();

    private static TrendingItem Item(string tag, string name, int? sales, decimal profit, decimal supplierPrice, TrendingStatus status = TrendingStatus.New) => new()
    {
        Id = Guid.NewGuid(),
        Supplier = TrendingSupplier.AmazonUS,
        SupplierItemId = $"B0{Guid.NewGuid():N}"[..10].ToUpperInvariant(),
        SupplierPrice = supplierPrice,
        EbayItemId = Random.Shared.NextInt64(100000000000, 999999999999).ToString(),
        EbayUrl = "https://www.ebay.com/itm/1",
        EbayTitle = $"{tag} {name}",
        EbayPrice = supplierPrice + 10m,
        Sales = sales,
        Profit = profit,
        Status = status,
        Origin = TrendingOrigin.ZikAutopilot,
        LastSeenAt = DateTimeOffset.UtcNow
    };

    private async Task SeedAsync(params TrendingItem[] items)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.TrendingItems.AddRange(items);
        await db.SaveChangesAsync();
    }

    private async Task<(HttpClient Client, Guid TeamId)> AdminAsync()
    {
        var client = _factory.CreateClient();
        var token = await TestAuth.LoginAsync(client, CustomWebAppFactory.AdminEmail, CustomWebAppFactory.AdminPassword);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var teams = await client.GetFromJsonAsync<JsonElement>("/api/teams");
        return (client, teams[0].GetProperty("id").GetGuid());
    }

    private async Task<HttpClient> UserClientAsync(HttpClient admin, Guid teamId, string role)
    {
        var email = $"{role.ToLowerInvariant()}-{Guid.NewGuid():N}@test.local";
        const string password = "TrendingRole123!";
        (await admin.PostAsJsonAsync("/api/users", new { email, password, displayName = role, role, teamId })).EnsureSuccessStatusCode();
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await TestAuth.LoginAsync(client, email, password));
        return client;
    }
}

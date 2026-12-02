using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

/// <summary>Test cho các lỗi RBAC/auth tìm thấy trong đợt review 2026-09-03.</summary>
public class ReviewFixesAuthTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;
    private static readonly JsonSerializerOptions Json = TestAuth.Json;

    public ReviewFixesAuthTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    private static async Task<(Guid Id, HttpClient Client, string Token)> CreateAndLoginAsync(
        CustomWebAppFactory factory, HttpClient admin, string role, Guid? teamId, string password = "ReviewFix12345!")
    {
        var email = $"{role.ToLowerInvariant()}-{Guid.NewGuid():N}@test.local";
        var created = await admin.PostAsJsonAsync("/api/users", new { email, password, displayName = $"User {role}", role, teamId });
        if (!created.IsSuccessStatusCode) throw new InvalidOperationException(await created.Content.ReadAsStringAsync());
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("id").GetGuid();
        var client = factory.CreateClient();
        var token = await TestAuth.LoginAsync(client, email, password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return (id, client, token);
    }

    [Fact]
    public async Task Employee_dashboard_hides_profit_cogs_and_staff_revenue()
    {
        var (admin, teamId, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var (employeeId, employee, _) = await CreateAndLoginAsync(_factory, admin, "Employee", teamId);
        (await admin.PutAsJsonAsync($"/api/ebay-accounts/{accountId}/assignments", new { userIds = new[] { employeeId } })).EnsureSuccessStatusCode();

        var summary = await employee.GetFromJsonAsync<JsonElement>("/api/dashboard/summary?days=30");
        Assert.False(summary.GetProperty("financeVisible").GetBoolean());
        Assert.Equal(JsonValueKind.Null, summary.GetProperty("netProfit").ValueKind);
        Assert.Equal(JsonValueKind.Null, summary.GetProperty("cogs").ValueKind);
        Assert.Equal(JsonValueKind.Null, summary.GetProperty("profitMargin").ValueKind);
        Assert.Equal(0, summary.GetProperty("staffRanking").GetArrayLength());
        Assert.All(summary.GetProperty("orderTrend").EnumerateArray(), point => Assert.Equal(JsonValueKind.Null, point.GetProperty("profit").ValueKind));

        var health = await employee.GetFromJsonAsync<JsonElement>("/api/account-health");
        Assert.All(health.GetProperty("accounts").EnumerateArray(), row => Assert.Equal(JsonValueKind.Null, row.GetProperty("onHoldFunds").ValueKind));

        var adminSummary = await admin.GetFromJsonAsync<JsonElement>("/api/dashboard/summary?days=30");
        Assert.True(adminSummary.GetProperty("financeVisible").GetBoolean());
        Assert.NotEqual(JsonValueKind.Null, adminSummary.GetProperty("netProfit").ValueKind);
    }

    [Fact]
    public async Task Demoted_team_admin_cannot_use_old_token_to_create_system_admin()
    {
        var (admin, teamId, _, _) = await TestAuth.SeedListingContextAsync(_factory);
        var (teamAdminId, teamAdmin, _) = await CreateAndLoginAsync(_factory, admin, "TeamAdmin", teamId);

        // Đang là TeamAdmin: tạo được Employee trong team mình, không tạo được SystemAdmin
        var okCreate = await teamAdmin.PostAsJsonAsync("/api/users", new { email = $"e-{Guid.NewGuid():N}@test.local", password = "ReviewFix12345!", displayName = "Nhân viên", role = "Employee", teamId });
        okCreate.EnsureSuccessStatusCode();
        var escalate = await teamAdmin.PostAsJsonAsync("/api/users", new { email = $"sa-{Guid.NewGuid():N}@test.local", password = "ReviewFix12345!", displayName = "SA", role = "SystemAdmin", teamId = (Guid?)null });
        Assert.Equal(HttpStatusCode.Forbidden, escalate.StatusCode);

        // Bị hạ xuống Employee → token cũ hết hiệu lực ngay, không thể tạo SystemAdmin
        (await admin.PutAsJsonAsync($"/api/users/{teamAdminId}", new { role = "Employee" })).EnsureSuccessStatusCode();
        var stale = await teamAdmin.PostAsJsonAsync("/api/users", new { email = $"sa-{Guid.NewGuid():N}@test.local", password = "ReviewFix12345!", displayName = "SA", role = "SystemAdmin", teamId = (Guid?)null });
        Assert.Equal(HttpStatusCode.Unauthorized, stale.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.Users.AnyAsync(u => u.DisplayName == "SA"));
    }

    [Fact]
    public async Task Accountant_cannot_create_api_key_or_listing_template()
    {
        var (admin, teamId, _, _) = await TestAuth.SeedListingContextAsync(_factory);
        var (_, accountant, _) = await CreateAndLoginAsync(_factory, admin, "Accountant", teamId);

        var key = await accountant.PostAsJsonAsync("/api/api-keys", new { teamId, name = "should-fail" });
        Assert.Equal(HttpStatusCode.Forbidden, key.StatusCode);

        var template = await accountant.PostAsJsonAsync("/api/listing-templates", new
        {
            teamId, name = "Tpl", channel = "Pod", podKind = "TShirt2D", titlePattern = "{{title}}", descriptionPattern = "x", marketplaceId = "EBAY_US"
        });
        Assert.Equal(HttpStatusCode.Forbidden, template.StatusCode);
    }

    [Fact]
    public async Task Change_password_and_admin_reset_invalidate_old_tokens()
    {
        var (admin, teamId, _, _) = await TestAuth.SeedListingContextAsync(_factory);
        var (userId, user, oldToken) = await CreateAndLoginAsync(_factory, admin, "Employee", teamId, "FirstPass12345!");

        var weak = await user.PostAsJsonAsync("/api/auth/change-password", new { currentPassword = "FirstPass12345!", newPassword = "Password1" });
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
        var wrongCurrent = await user.PostAsJsonAsync("/api/auth/change-password", new { currentPassword = "nope-nope-nope", newPassword = "SecondPass12345!" });
        Assert.Equal(HttpStatusCode.BadRequest, wrongCurrent.StatusCode);

        var changed = await user.PostAsJsonAsync("/api/auth/change-password", new { currentPassword = "FirstPass12345!", newPassword = "SecondPass12345!" });
        changed.EnsureSuccessStatusCode();
        var newToken = (await changed.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("accessToken").GetString()!;

        var stale = _factory.CreateClient();
        stale.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", oldToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await stale.GetAsync("/api/auth/me")).StatusCode);

        var fresh = _factory.CreateClient();
        fresh.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", newToken);
        Assert.Equal(HttpStatusCode.OK, (await fresh.GetAsync("/api/auth/me")).StatusCode);

        var email = (await fresh.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("email").GetString()!;
        var oldLogin = await _factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { email, password = "FirstPass12345!" });
        Assert.Equal(HttpStatusCode.Unauthorized, oldLogin.StatusCode);

        // Admin đặt lại mật khẩu → token đang dùng cũng hết hiệu lực
        (await admin.PostAsJsonAsync($"/api/users/{userId}/reset-password", new { newPassword = "ThirdPass12345!" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await fresh.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { email, password = "ThirdPass12345!" })).StatusCode);
    }

    [Fact]
    public async Task Moving_user_to_another_team_removes_store_assignments_and_old_token()
    {
        var (admin, teamId, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var (employeeId, employee, _) = await CreateAndLoginAsync(_factory, admin, "Employee", teamId);
        (await admin.PutAsJsonAsync($"/api/ebay-accounts/{accountId}/assignments", new { userIds = new[] { employeeId } })).EnsureSuccessStatusCode();
        var visibleBefore = await employee.GetFromJsonAsync<JsonElement>("/api/ebay-accounts");
        Assert.Contains(visibleBefore.EnumerateArray(), a => a.GetProperty("id").GetGuid() == accountId);

        var teamB = await admin.PostAsJsonAsync("/api/teams", new { name = $"Team B {Guid.NewGuid():N}"[..18] });
        teamB.EnsureSuccessStatusCode();
        var teamBId = (await teamB.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("id").GetGuid();
        (await admin.PutAsJsonAsync($"/api/users/{employeeId}", new { teamId = teamBId })).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Unauthorized, (await employee.GetAsync("/api/ebay-accounts")).StatusCode);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.EbayAccountAssignments.AnyAsync(a => a.UserId == employeeId));
    }
}

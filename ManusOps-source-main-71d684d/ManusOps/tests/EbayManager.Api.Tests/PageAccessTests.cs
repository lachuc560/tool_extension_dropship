using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

public class PageAccessTests(CustomWebAppFactory factory) : IClassFixture<CustomWebAppFactory>
{
    private async Task<HttpClient> LoginAsync(string email, string password)
    {
        var client = factory.CreateClient();
        var token = await TestAuth.LoginAsync(client, email, password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    [Theory]
    [InlineData(UserRole.SystemAdmin, "/dropship", true, true, true, true)]
    [InlineData(UserRole.TeamAdmin, "/ebay-accounts", true, true, true, false)]
    [InlineData(UserRole.Employee, "/my-work", true, false, false, false)]
    [InlineData(UserRole.Accountant, "/finance", false, true, false, false)]
    public async Task Account_receives_its_fixed_preset_immediately(UserRole role, string home,
        bool canCrawl, bool canReport, bool canManageTeam, bool canManageSystem)
    {
        using var admin = await LoginAsync(CustomWebAppFactory.AdminEmail, CustomWebAppFactory.AdminPassword);
        var email = CustomWebAppFactory.AdminEmail;
        var password = CustomWebAppFactory.AdminPassword;
        if (role != UserRole.SystemAdmin)
        {
            var teams = await admin.GetFromJsonAsync<JsonElement>("/api/teams");
            var teamId = teams[0].GetProperty("id").GetGuid();
            email = $"page-{Guid.NewGuid():N}@test.local";
            password = "PageAccess12345!";
            (await admin.PostAsJsonAsync("/api/users", new { email, password, displayName = "Kiểm thử", role = role.ToString(), teamId })).EnsureSuccessStatusCode();
        }
        using var client = await LoginAsync(email, password);
        var body = await client.GetFromJsonAsync<JsonElement>("/api/page-access");
        Assert.Equal(role.ToString(), body.GetProperty("role").GetString());
        Assert.Equal(home, body.GetProperty("homePath").GetString());
        var rules = body.GetProperty("rules").EnumerateArray().ToList();
        Assert.All(rules, row => Assert.Equal(role.ToString(), row.GetProperty("role").GetString()));
        var allowed = rules.Where(x => x.GetProperty("allowed").GetBoolean())
            .Select(x => x.GetProperty("path").GetString()!).ToHashSet();
        var pages = body.GetProperty("pages").EnumerateArray().Select(x => x.GetProperty("path").GetString()!).ToHashSet();
        Assert.True(allowed.SetEquals(pages));
        Assert.Contains(home, allowed);
        Assert.Contains("/orders", allowed);
        Assert.Contains("/inbox", allowed);
        Assert.Equal(canCrawl, allowed.Contains("/dropship/crawler"));
        Assert.Equal(canCrawl, allowed.Contains("/dropship/csv-studio"));
        Assert.Equal(canReport, allowed.Contains("/finance"));
        Assert.Equal(canReport, allowed.Contains("/analytics"));
        Assert.Equal(canManageTeam, allowed.Contains("/staff-access"));
        Assert.Equal(canManageSystem, allowed.Contains("/teams"));
        Assert.Equal(canManageSystem, allowed.Contains("/dropship/trending"));
        Assert.Equal(body.GetProperty("rules").GetRawText(), body.GetProperty("defaults").GetRawText());
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await client.PutAsJsonAsync("/api/page-access", new
            { rules = new[] { new { role = "Employee", path = "/finance", allowed = true } } })).StatusCode);
    }

    [Fact]
    public async Task Stored_override_cannot_revoke_the_administrators_home()
    {
        using var admin = await LoginAsync(CustomWebAppFactory.AdminEmail, CustomWebAppFactory.AdminPassword);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.RolePageAccess.Add(new RolePageAccess { Role = UserRole.SystemAdmin, Path = "/dropship", Allowed = false });
        await db.SaveChangesAsync();

        var body = await admin.GetFromJsonAsync<JsonElement>("/api/page-access");
        Assert.All(body.GetProperty("rules").EnumerateArray(), rule => Assert.True(rule.GetProperty("allowed").GetBoolean()));
    }
}

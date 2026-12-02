using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Common.Cache;
using EbayManager.Api.Common.Security;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

public class EbayOAuthTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public EbayOAuthTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Connect_returns_sandbox_url_with_state()
    {
        var (client, teamId) = await AdminClientWithTeamAsync();
        var response = await client.PostAsJsonAsync("/api/ebay-accounts/connect", new { teamId });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Json);
        var url = body.GetProperty("authorizationUrl").GetString()!;
        Assert.Contains("auth.sandbox.ebay.com", url);
        Assert.Contains("state=", url);
        Assert.Contains("TestRuName-Sandbox", url);
        Assert.Equal("Sandbox", body.GetProperty("environment").GetString());
        Assert.DoesNotContain("test-client-secret", url);
    }

    [Fact]
    public async Task Callback_with_invalid_state_redirects_with_error()
    {
        var client = _factory.CreateClient(new() { AllowAutoRedirect = false });
        var response = await client.GetAsync("/api/integrations/ebay/oauth/callback?code=abc&state=unknown");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location?.ToString() ?? string.Empty;
        Assert.Contains("error=", location);
        Assert.DoesNotContain("fake-access-token", location);
    }

    [Fact]
    public async Task Callback_with_expired_state_redirects_with_error()
    {
        var teamId = await CreateTeamAsync();
        var adminId = await GetAdminIdAsync();
        var states = _factory.Services.GetRequiredService<IOauthStateStore>();
        await states.SaveAsync("expired-state", new OAuthStatePayload
        {
            UserId = adminId,
            TeamId = teamId,
            Environment = "Sandbox"
        }, TimeSpan.FromMinutes(-1), CancellationToken.None);

        var exchangeCalls = _factory.FakeEbay.ExchangeCalls;
        var client = _factory.CreateClient(new() { AllowAutoRedirect = false });
        var response = await client.GetAsync("/api/integrations/ebay/oauth/callback?code=ok&state=expired-state");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("error=", response.Headers.Location?.ToString());
        Assert.Equal(exchangeCalls, _factory.FakeEbay.ExchangeCalls);
    }

    [Fact]
    public async Task Valid_callback_saves_encrypted_tokens_and_is_one_time()
    {
        var teamId = await CreateTeamAsync();
        var adminId = await GetAdminIdAsync();
        var states = _factory.Services.GetRequiredService<IOauthStateStore>();
        await states.SaveAsync("valid-state", new OAuthStatePayload
        {
            UserId = adminId,
            TeamId = teamId,
            Environment = "Sandbox"
        }, TimeSpan.FromMinutes(10), CancellationToken.None);

        var client = _factory.CreateClient(new() { AllowAutoRedirect = false });
        var first = await client.GetAsync("/api/integrations/ebay/oauth/callback?code=ok-code&state=valid-state");
        Assert.Equal(HttpStatusCode.Redirect, first.StatusCode);
        Assert.Contains("connected=1", first.Headers.Location?.ToString());

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var protector = scope.ServiceProvider.GetRequiredService<ITokenProtector>();
            var account = Assert.Single(db.EbayAccounts.Where(a => a.TeamId == teamId));
            Assert.Equal("sandbox-seller-1", account.EbayUserId);
            Assert.Equal("Sandbox Store", account.StoreName);
            Assert.NotEqual("fake-access-token", account.EncryptedAccessToken);
            Assert.Equal("fake-access-token", protector.Unprotect(account.EncryptedAccessToken));
            Assert.Equal("fake-refresh-token", protector.Unprotect(account.EncryptedRefreshToken));
        }

        var second = await client.GetAsync("/api/integrations/ebay/oauth/callback?code=ok-code&state=valid-state");
        Assert.Contains("error=", second.Headers.Location?.ToString());

        var (adminClient, _) = await AdminClientWithTeamAsync();
        var listed = await adminClient.GetFromJsonAsync<JsonElement>("/api/ebay-accounts");
        var json = listed.GetRawText();
        Assert.DoesNotContain("fake-access-token", json);
        Assert.DoesNotContain("fake-refresh-token", json);
        Assert.DoesNotContain("EncryptedAccessToken", json);
        Assert.DoesNotContain("test-client-secret-do-not-log", string.Join('\n', _factory.Logs.Messages));
        Assert.DoesNotContain("fake-access-token", string.Join('\n', _factory.Logs.Messages));
    }

    [Fact]
    public async Task Duplicate_seller_in_same_team_is_rejected()
    {
        var teamId = await CreateTeamAsync();
        var adminId = await GetAdminIdAsync();
        await SeedStateAndCallback("dup-1", adminId, teamId);
        await SeedStateAndCallback("dup-2", adminId, teamId);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(1, db.EbayAccounts.Count(a => a.TeamId == teamId && a.Status != EbayAccountStatus.Disconnected));
    }

    private async Task SeedStateAndCallback(string state, Guid adminId, Guid teamId)
    {
        var states = _factory.Services.GetRequiredService<IOauthStateStore>();
        await states.SaveAsync(state, new OAuthStatePayload
        {
            UserId = adminId,
            TeamId = teamId,
            Environment = "Sandbox"
        }, TimeSpan.FromMinutes(10), CancellationToken.None);
        var client = _factory.CreateClient(new() { AllowAutoRedirect = false });
        await client.GetAsync($"/api/integrations/ebay/oauth/callback?code=ok&state={state}");
    }

    private async Task<(HttpClient Client, Guid TeamId)> AdminClientWithTeamAsync()
    {
        var client = _factory.CreateClient();
        var token = await LoginAsync(client, CustomWebAppFactory.AdminEmail, CustomWebAppFactory.AdminPassword);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var created = await client.PostAsJsonAsync("/api/teams", new { name = $"OAuth Team {Guid.NewGuid():N}"[..22] });
        created.EnsureSuccessStatusCode();
        var team = await created.Content.ReadFromJsonAsync<JsonElement>(Json);
        return (client, team.GetProperty("id").GetGuid());
    }

    private async Task<Guid> CreateTeamAsync()
    {
        var (client, teamId) = await AdminClientWithTeamAsync();
        client.Dispose();
        return teamId;
    }

    private async Task<Guid> GetAdminIdAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return db.Users.Single(u => u.Email == CustomWebAppFactory.AdminEmail).Id;
    }

    private static async Task<string> LoginAsync(HttpClient client, string email, string password)
    {
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Json);
        return body.GetProperty("accessToken").GetString()!;
    }
}

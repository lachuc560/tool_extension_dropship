using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Common.Security;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

public class EbayAccountAuthorizationAndRefreshTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public EbayAccountAuthorizationAndRefreshTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Team_b_cannot_see_or_refresh_team_a_store()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        Guid teamAStoreId;
        const string password = "TeamAdminPassword123";

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
            var protector = scope.ServiceProvider.GetRequiredService<ITokenProtector>();
            var teamA = new Team { Id = Guid.NewGuid(), Name = $"Store Team A {suffix}", IsActive = true };
            var teamB = new Team { Id = Guid.NewGuid(), Name = $"Store Team B {suffix}", IsActive = true };
            db.Teams.AddRange(teamA, teamB);
            var adminA = User(teamA.Id, $"sa-{suffix}@example.com", "Admin A", UserRole.TeamAdmin, hasher, password);
            var adminB = User(teamB.Id, $"sb-{suffix}@example.com", "Admin B", UserRole.TeamAdmin, hasher, password);
            var employeeA = User(teamA.Id, $"ea-{suffix}@example.com", "Emp A", UserRole.Employee, hasher, password);
            db.Users.AddRange(adminA, adminB, employeeA);
            var store = new EbayAccount
            {
                Id = Guid.NewGuid(),
                TeamId = teamA.Id,
                Environment = "Sandbox",
                EbayUserId = $"seller-{suffix}",
                StoreName = "Team A Store",
                EncryptedAccessToken = protector.Protect("old-access"),
                EncryptedRefreshToken = protector.Protect("old-refresh"),
                AccessTokenExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-5),
                Status = EbayAccountStatus.Active,
                ConnectedByUserId = adminA.Id
            };
            db.EbayAccounts.Add(store);
            await db.SaveChangesAsync();
            teamAStoreId = store.Id;
        }

        var clientB = await LoginClient($"sb-{suffix}@example.com", password);
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.GetAsync($"/api/ebay-accounts/{teamAStoreId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.PostAsync($"/api/ebay-accounts/{teamAStoreId}/refresh", null)).StatusCode);
        var listedB = await clientB.GetFromJsonAsync<JsonElement>("/api/ebay-accounts");
        foreach (var item in listedB.EnumerateArray())
        {
            Assert.NotEqual(teamAStoreId, item.GetProperty("id").GetGuid());
        }

        var employee = await LoginClient($"ea-{suffix}@example.com", password);
        Assert.Equal(HttpStatusCode.NotFound, (await employee.GetAsync($"/api/ebay-accounts/{teamAStoreId}")).StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var employeeId = db.Users.Single(u => u.Email == $"ea-{suffix}@example.com").Id;
            db.EbayAccountAssignments.Add(new EbayAccountAssignment
            {
                Id = Guid.NewGuid(),
                EbayAccountId = teamAStoreId,
                UserId = employeeId,
                AssignedByUserId = employeeId
            });
            await db.SaveChangesAsync();
        }

        employee = await LoginClient($"ea-{suffix}@example.com", password);
        Assert.Equal(HttpStatusCode.OK, (await employee.GetAsync($"/api/ebay-accounts/{teamAStoreId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.PostAsJsonAsync("/api/ebay-accounts/connect", new { teamId = Guid.NewGuid() })).StatusCode);
    }

    [Fact]
    public async Task Refresh_updates_access_token_and_revoked_refresh_marks_reconnect()
    {
        Guid storeId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var protector = scope.ServiceProvider.GetRequiredService<ITokenProtector>();
            var team = new Team { Id = Guid.NewGuid(), Name = $"Refresh {Guid.NewGuid():N}"[..18], IsActive = true };
            db.Teams.Add(team);
            var store = new EbayAccount
            {
                Id = Guid.NewGuid(),
                TeamId = team.Id,
                Environment = "Sandbox",
                EbayUserId = "refresh-seller",
                StoreName = "Refresh Store",
                EncryptedAccessToken = protector.Protect("old-access"),
                EncryptedRefreshToken = protector.Protect("old-refresh"),
                AccessTokenExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-10),
                Status = EbayAccountStatus.Active,
                ConnectedByUserId = Guid.NewGuid()
            };
            db.EbayAccounts.Add(store);
            await db.SaveChangesAsync();
            storeId = store.Id;
        }

        var admin = await LoginClient(CustomWebAppFactory.AdminEmail, CustomWebAppFactory.AdminPassword);
        _factory.FakeEbay.RevokeRefresh = false;
        var refreshed = await admin.PostAsync($"/api/ebay-accounts/{storeId}/refresh", null);
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var protector = scope.ServiceProvider.GetRequiredService<ITokenProtector>();
            var store = db.EbayAccounts.Single(a => a.Id == storeId);
            Assert.Equal("fake-access-token-refreshed", protector.Unprotect(store.EncryptedAccessToken));
            Assert.Equal(EbayAccountStatus.Active, store.Status);
        }

        _factory.FakeEbay.RevokeRefresh = true;
        var revoked = await admin.PostAsync($"/api/ebay-accounts/{storeId}/refresh", null);
        Assert.Equal(HttpStatusCode.Conflict, revoked.StatusCode);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var store = db.EbayAccounts.Single(a => a.Id == storeId);
            Assert.Equal(EbayAccountStatus.NeedsReconnect, store.Status);
            Assert.Equal(string.Empty, store.EncryptedAccessToken);
        }

        _factory.FakeEbay.RevokeRefresh = false;
    }

    [Fact]
    public void Token_protector_round_trips_and_does_not_store_plaintext()
    {
        var protector = new TokenProtector("TEST_TOKEN_ENCRYPTION_KEY_32B!!!"u8.ToArray());
        var protectedText = protector.Protect("super-secret-token");
        Assert.DoesNotContain("super-secret-token", protectedText);
        Assert.Equal("super-secret-token", protector.Unprotect(protectedText));
    }

    [Fact]
    public async Task Corrupt_stored_token_returns_reconnect_required_instead_of_500()
    {
        Guid storeId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var team = new Team { Id = Guid.NewGuid(), Name = "Corrupt Token Team", IsActive = true };
            db.Teams.Add(team);
            var store = new EbayAccount
            {
                Id = Guid.NewGuid(),
                TeamId = team.Id,
                Environment = "Sandbox",
                EbayUserId = $"corrupt-{Guid.NewGuid():N}",
                Username = "corrupt_user",
                EncryptedAccessToken = "not-valid-ciphertext",
                EncryptedRefreshToken = "not-valid-refresh",
                AccessTokenExpiresAt = DateTimeOffset.UtcNow.AddHours(1),
                Status = EbayAccountStatus.Active,
                ConnectedByUserId = Guid.NewGuid()
            };
            db.EbayAccounts.Add(store);
            await db.SaveChangesAsync();
            storeId = store.Id;
        }

        var admin = await LoginClient(CustomWebAppFactory.AdminEmail, CustomWebAppFactory.AdminPassword);
        var response = await admin.PostAsync($"/api/ebay-accounts/{storeId}/refresh", null);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("ebay_reconnect_required", body);
    }

    private static User User(Guid teamId, string email, string name, UserRole role, IPasswordHasher<User> hasher, string password)
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            TeamId = teamId,
            Email = email,
            DisplayName = name,
            Role = role,
            IsActive = true
        };
        user.PasswordHash = hasher.HashPassword(user, password);
        return user;
    }

    private async Task<HttpClient> LoginClient(string email, string password)
    {
        var client = _factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Json);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.GetProperty("accessToken").GetString());
        return client;
    }
}

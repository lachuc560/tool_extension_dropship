using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

public class AuthorizationIsolationTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public AuthorizationIsolationTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Team_admin_cannot_read_another_team_or_its_users()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        Guid teamAId;
        Guid teamBId;
        Guid userBId;
        const string password = "TeamAdminPassword123";

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();

            var teamA = new Team { Id = Guid.NewGuid(), Name = $"Team A {suffix}", IsActive = true };
            var teamB = new Team { Id = Guid.NewGuid(), Name = $"Team B {suffix}", IsActive = true };
            db.Teams.AddRange(teamA, teamB);

            var adminA = new User
            {
                Id = Guid.NewGuid(),
                TeamId = teamA.Id,
                Email = $"admin-a-{suffix}@example.com",
                DisplayName = "Admin A",
                Role = UserRole.TeamAdmin,
                IsActive = true
            };
            adminA.PasswordHash = hasher.HashPassword(adminA, password);

            var adminB = new User
            {
                Id = Guid.NewGuid(),
                TeamId = teamB.Id,
                Email = $"admin-b-{suffix}@example.com",
                DisplayName = "Admin B",
                Role = UserRole.TeamAdmin,
                IsActive = true
            };
            adminB.PasswordHash = hasher.HashPassword(adminB, password);

            db.Users.AddRange(adminA, adminB);
            await db.SaveChangesAsync();

            teamAId = teamA.Id;
            teamBId = teamB.Id;
            userBId = adminB.Id;
        }

        var client = _factory.CreateClient();
        var token = await LoginAsync(client, $"admin-a-{suffix}@example.com", password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var otherTeam = await client.GetAsync($"/api/teams/{teamBId}");
        Assert.Equal(HttpStatusCode.NotFound, otherTeam.StatusCode);

        var ownTeam = await client.GetAsync($"/api/teams/{teamAId}");
        Assert.Equal(HttpStatusCode.OK, ownTeam.StatusCode);

        var otherUser = await client.GetAsync($"/api/users/{userBId}");
        Assert.Equal(HttpStatusCode.NotFound, otherUser.StatusCode);

        var listedTeams = await client.GetFromJsonAsync<JsonElement>("/api/teams");
        Assert.Equal(JsonValueKind.Array, listedTeams.ValueKind);
        foreach (var team in listedTeams.EnumerateArray())
        {
            Assert.NotEqual(teamBId, team.GetProperty("id").GetGuid());
        }

        var listedUsers = await client.GetFromJsonAsync<JsonElement>("/api/users");
        foreach (var user in listedUsers.EnumerateArray())
        {
            Assert.NotEqual(userBId, user.GetProperty("id").GetGuid());
        }

        var createOnOtherTeam = await client.PostAsJsonAsync("/api/users", new
        {
            email = $"intruder-{suffix}@example.com",
            password = "AnotherPassword123",
            displayName = "Intruder",
            role = "Employee",
            teamId = teamBId
        });
        Assert.Equal(HttpStatusCode.Forbidden, createOnOtherTeam.StatusCode);
    }

    [Fact]
    public async Task Employee_cannot_create_team()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        const string password = "EmployeePassword123";

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
            var team = new Team { Id = Guid.NewGuid(), Name = $"Emp Team {suffix}", IsActive = true };
            db.Teams.Add(team);
            var employee = new User
            {
                Id = Guid.NewGuid(),
                TeamId = team.Id,
                Email = $"emp-{suffix}@example.com",
                DisplayName = "Employee",
                Role = UserRole.Employee,
                IsActive = true
            };
            employee.PasswordHash = hasher.HashPassword(employee, password);
            db.Users.Add(employee);
            await db.SaveChangesAsync();
        }

        var client = _factory.CreateClient();
        var token = await LoginAsync(client, $"emp-{suffix}@example.com", password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await client.PostAsJsonAsync("/api/teams", new { name = $"Hacked {suffix}" });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private static async Task<string> LoginAsync(HttpClient client, string email, string password)
    {
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Json);
        return body.GetProperty("accessToken").GetString()!;
    }
}

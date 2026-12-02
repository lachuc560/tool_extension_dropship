using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

public class AuditAndSearchTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public AuditAndSearchTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Audit_page_is_team_scoped_and_hidden_from_employee()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        const string password = "AuditScopePassword123!";
        var teamA = Guid.NewGuid();
        var teamB = Guid.NewGuid();
        var adminA = await SeedUserAsync(teamA, $"audit-admin-a-{suffix}@example.com", UserRole.TeamAdmin, password);
        var adminB = await SeedUserAsync(teamB, $"audit-admin-b-{suffix}@example.com", UserRole.TeamAdmin, password);
        var employeeA = await SeedUserAsync(teamA, $"audit-employee-{suffix}@example.com", UserRole.Employee, password);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.AuditLogs.AddRange(
                new AuditLog { Id = Guid.NewGuid(), ActorUserId = adminA.Id, Action = "order.assign", EntityType = nameof(EbayOrder), EntityId = Guid.NewGuid().ToString() },
                new AuditLog { Id = Guid.NewGuid(), ActorUserId = adminB.Id, Action = "listing.publish", EntityType = nameof(Listing), EntityId = Guid.NewGuid().ToString() });
            await db.SaveChangesAsync();
        }

        var adminClient = await AuthenticatedClientAsync(adminA.Email, password);
        var page = await adminClient.GetFromJsonAsync<JsonElement>("/api/audit-logs");
        Assert.Equal(1, page.GetProperty("total").GetInt32());
        Assert.Equal("order.assign", page.GetProperty("items")[0].GetProperty("action").GetString());
        Assert.Equal("Phân công đơn", page.GetProperty("items")[0].GetProperty("actionLabel").GetString());

        var employeeClient = await AuthenticatedClientAsync(employeeA.Email, password);
        Assert.Equal(HttpStatusCode.Forbidden, (await employeeClient.GetAsync("/api/audit-logs")).StatusCode);
    }

    [Fact]
    public async Task Global_search_finds_tracking_server_side_and_respects_assigned_shops()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        const string password = "GlobalSearchPassword123!";
        var teamId = Guid.NewGuid();
        var admin = await SeedUserAsync(teamId, $"search-admin-{suffix}@example.com", UserRole.TeamAdmin, password);
        var employee = await SeedUserAsync(teamId, $"search-employee-{suffix}@example.com", UserRole.Employee, password);
        var ownOrderId = Guid.NewGuid();
        var hiddenOrderId = Guid.NewGuid();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var ownStore = Store(teamId, admin.Id, $"own-{suffix}");
            var hiddenStore = Store(teamId, admin.Id, $"hidden-{suffix}");
            db.EbayAccounts.AddRange(ownStore, hiddenStore);
            db.EbayAccountAssignments.Add(new EbayAccountAssignment
            {
                Id = Guid.NewGuid(), EbayAccountId = ownStore.Id, UserId = employee.Id, AssignedByUserId = admin.Id
            });
            db.EbayOrders.AddRange(
                new EbayOrder { Id = ownOrderId, TeamId = teamId, EbayAccountId = ownStore.Id, EbayOrderId = $"OWN-{suffix}", OrderDate = DateTimeOffset.UtcNow },
                new EbayOrder { Id = hiddenOrderId, TeamId = teamId, EbayAccountId = hiddenStore.Id, EbayOrderId = $"HIDDEN-{suffix}", OrderDate = DateTimeOffset.UtcNow });
            db.EbayOrderLines.AddRange(
                new EbayOrderLine { Id = Guid.NewGuid(), OrderId = ownOrderId, LineItemId = "1", Title = "Own", TrackingNumber = $"TRACK-{suffix}" },
                new EbayOrderLine { Id = Guid.NewGuid(), OrderId = hiddenOrderId, LineItemId = "2", Title = "Hidden", TrackingNumber = $"TRACK-{suffix}" });
            db.Products.Add(new Product
            {
                Id = Guid.NewGuid(), TeamId = teamId, Sku = $"SKU-{suffix}", Title = $"Sản phẩm tìm kiếm {suffix}", SalePrice = 10, Currency = "USD"
            });
            await db.SaveChangesAsync();
        }

        var client = await AuthenticatedClientAsync(employee.Email, password);
        var trackingResults = await client.GetFromJsonAsync<JsonElement>($"/api/search?q=TRACK-{suffix}");
        Assert.Single(trackingResults.EnumerateArray());
        Assert.Equal($"/orders/{ownOrderId}", trackingResults[0].GetProperty("to").GetString());

        var skuResults = await client.GetFromJsonAsync<JsonElement>($"/api/search?q=SKU-{suffix}");
        Assert.Contains(skuResults.EnumerateArray(), item => item.GetProperty("kind").GetString() == "product");
        Assert.Empty((await client.GetFromJsonAsync<JsonElement>("/api/search?q=x")).EnumerateArray());
    }

    private async Task<User> SeedUserAsync(Guid teamId, string email, UserRole role, string password)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
        if (!db.Teams.Any(team => team.Id == teamId))
        {
            db.Teams.Add(new Team { Id = teamId, Name = $"Team {teamId:N}", IsActive = true });
        }

        var user = new User
        {
            Id = Guid.NewGuid(), TeamId = teamId, Email = email, DisplayName = email.Split('@')[0], Role = role, IsActive = true
        };
        user.PasswordHash = hasher.HashPassword(user, password);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    private async Task<HttpClient> AuthenticatedClientAsync(string email, string password)
    {
        var client = _factory.CreateClient();
        var token = await TestAuth.LoginAsync(client, email, password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static EbayAccount Store(Guid teamId, Guid adminId, string code) => new()
    {
        Id = Guid.NewGuid(), TeamId = teamId, Environment = "Sandbox", EbayUserId = code, StoreName = code,
        EncryptedAccessToken = "protected", EncryptedRefreshToken = "protected", AccessTokenExpiresAt = DateTimeOffset.UtcNow.AddHours(1),
        Status = EbayAccountStatus.Active, ConnectedAt = DateTimeOffset.UtcNow, ConnectedByUserId = adminId
    };
}

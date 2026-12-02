using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Common.Security;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

public class AlertRuleTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public AlertRuleTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Team_admin_can_manage_rules_and_mutations_are_audited()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var password = "AlertAdminPassword123!";
        var (teamId, email, _) = await SeedUserAsync(suffix, UserRole.TeamAdmin, password);
        var client = await AuthenticatedClientAsync(email, password);

        var create = await client.PostAsJsonAsync("/api/alert-rules", new
        {
            teamId,
            eventKey = "order.overdue",
            thresholdHours = 24,
            channel = "InApp",
            template = "",
            isActive = true
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var created = await create.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json);
        var ruleId = created.GetProperty("id").GetGuid();
        Assert.Equal("Đơn quá hạn xử lý", created.GetProperty("eventLabel").GetString());
        Assert.Equal(24, created.GetProperty("thresholdHours").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(created.GetProperty("template").GetString()));

        var duplicate = await client.PostAsJsonAsync("/api/alert-rules", new
        {
            teamId,
            eventKey = "order.overdue",
            thresholdHours = 48,
            channel = "InApp",
            isActive = true
        });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        var listed = await client.GetFromJsonAsync<JsonElement>("/api/alert-rules");
        Assert.Contains(listed.EnumerateArray(), item => item.GetProperty("id").GetGuid() == ruleId);

        var update = await client.PutAsJsonAsync($"/api/alert-rules/{ruleId}", new
        {
            teamId,
            eventKey = "order.overdue",
            thresholdHours = 12,
            channel = "InApp",
            template = "Đơn {{order_id}} cần xử lý: {{url}}",
            isActive = false
        });
        update.EnsureSuccessStatusCode();
        var updated = await update.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json);
        Assert.Equal(12, updated.GetProperty("thresholdHours").GetInt32());
        Assert.False(updated.GetProperty("isActive").GetBoolean());

        var delete = await client.DeleteAsync($"/api/alert-rules/{ruleId}");
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.AlertRules.AnyAsync(rule => rule.Id == ruleId));
        var auditActions = await db.AuditLogs
            .Where(log => log.EntityType == nameof(AlertRule) && log.EntityId == ruleId.ToString())
            .Select(log => log.Action)
            .ToListAsync();
        Assert.Contains("alert_rule.create", auditActions);
        Assert.Contains("alert_rule.update", auditActions);
        Assert.Contains("alert_rule.delete", auditActions);
    }

    [Fact]
    public async Task Rules_are_team_scoped_and_employees_cannot_open_admin_api()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        const string password = "AlertScopePassword123!";
        var (teamAId, adminAEmail, _) = await SeedUserAsync($"a-{suffix}", UserRole.TeamAdmin, password);
        var (teamBId, adminBEmail, _) = await SeedUserAsync($"b-{suffix}", UserRole.TeamAdmin, password);
        var (_, employeeEmail, _) = await SeedUserAsync($"e-{suffix}", UserRole.Employee, password, teamAId);

        var adminA = await AuthenticatedClientAsync(adminAEmail, password);
        var create = await adminA.PostAsJsonAsync("/api/alert-rules", new
        {
            teamId = teamAId,
            eventKey = "listing.push_failed",
            thresholdCount = 5,
            channel = "InApp",
            isActive = true
        });
        create.EnsureSuccessStatusCode();
        var created = await create.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json);
        var ruleId = created.GetProperty("id").GetGuid();

        var adminB = await AuthenticatedClientAsync(adminBEmail, password);
        Assert.Equal(HttpStatusCode.NotFound, (await adminB.GetAsync($"/api/alert-rules/{ruleId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await adminB.GetAsync($"/api/alert-rules?teamId={teamAId}")).StatusCode);

        var ownList = await adminB.GetFromJsonAsync<JsonElement>($"/api/alert-rules?teamId={teamBId}");
        Assert.DoesNotContain(ownList.EnumerateArray(), item => item.GetProperty("id").GetGuid() == ruleId);

        var employee = await AuthenticatedClientAsync(employeeEmail, password);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.GetAsync("/api/alert-rules")).StatusCode);
    }

    [Fact]
    public async Task Evaluation_detects_real_signals_and_deduplicates_delivery_history()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        const string password = "AlertEnginePassword123!";
        var (teamId, email, adminId) = await SeedUserAsync($"engine-{suffix}", UserRole.TeamAdmin, password);
        Guid orderId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var protector = scope.ServiceProvider.GetRequiredService<ITokenProtector>();
            var account = new EbayAccount
            {
                Id = Guid.NewGuid(),
                TeamId = teamId,
                Environment = "Sandbox",
                EbayUserId = $"engine-store-{suffix}",
                StoreName = $"Engine Store {suffix}",
                EncryptedAccessToken = protector.Protect("access"),
                EncryptedRefreshToken = protector.Protect("refresh"),
                AccessTokenExpiresAt = DateTimeOffset.UtcNow.AddHours(1),
                RefreshTokenExpiresAt = DateTimeOffset.UtcNow.AddMonths(8),
                Status = EbayAccountStatus.NeedsReconnect,
                ConnectedAt = DateTimeOffset.UtcNow.AddMonths(-1),
                ConnectedByUserId = adminId
            };
            orderId = Guid.NewGuid();
            db.EbayAccounts.Add(account);
            db.EbayOrders.Add(new EbayOrder
            {
                Id = orderId,
                TeamId = teamId,
                EbayAccountId = account.Id,
                EbayOrderId = $"ORDER-{suffix}",
                OrderDate = DateTimeOffset.UtcNow.AddDays(-2),
                PipelineStatus = OrderPipelineStatus.Unprocessed,
                Currency = "USD"
            });
            await db.SaveChangesAsync();
        }

        var client = await AuthenticatedClientAsync(email, password);
        foreach (var request in new object[]
        {
            new { teamId, eventKey = "order.overdue", thresholdHours = 24, channel = "InApp", isActive = true },
            new { teamId, eventKey = "shop.disconnected", channel = "InApp", isActive = true },
            new { teamId, eventKey = "return.open", channel = "InApp", isActive = true }
        })
        {
            (await client.PostAsJsonAsync("/api/alert-rules", request)).EnsureSuccessStatusCode();
        }

        var first = await client.PostAsync($"/api/alert-rules/evaluate?teamId={teamId}", null);
        first.EnsureSuccessStatusCode();
        var firstResult = await first.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json);
        Assert.Equal(3, firstResult.GetProperty("rulesEvaluated").GetInt32());
        Assert.Equal(2, firstResult.GetProperty("deliveriesCreated").GetInt32());
        Assert.Equal(1, firstResult.GetProperty("unsupportedRules").GetInt32());

        var deliveries = await client.GetFromJsonAsync<JsonElement>($"/api/alert-rules/deliveries?teamId={teamId}");
        Assert.Equal(2, deliveries.GetArrayLength());
        Assert.All(deliveries.EnumerateArray(), delivery =>
        {
            Assert.Equal("Detected", delivery.GetProperty("status").GetString());
            Assert.DoesNotContain("{{", delivery.GetProperty("message").GetString());
        });
        Assert.Contains(deliveries.EnumerateArray(), delivery =>
            delivery.GetProperty("targetUrl").GetString() == $"/orders/{orderId}");

        var websiteAlerts = await client.GetFromJsonAsync<JsonElement>("/api/alerts?take=20");
        Assert.Equal(2, websiteAlerts.GetProperty("unreadCount").GetInt32());
        var websiteItems = websiteAlerts.GetProperty("items");
        Assert.Equal(2, websiteItems.GetArrayLength());
        var firstAlertId = websiteItems[0].GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsync($"/api/alerts/{firstAlertId}/read", null)).StatusCode);
        var afterRead = await client.GetFromJsonAsync<JsonElement>("/api/alerts?take=20");
        Assert.Equal(1, afterRead.GetProperty("unreadCount").GetInt32());
        Assert.Contains(afterRead.GetProperty("items").EnumerateArray(), item =>
            item.GetProperty("id").GetGuid() == firstAlertId && item.GetProperty("isRead").GetBoolean());

        var readAll = await client.PutAsync("/api/alerts/read-all", null);
        readAll.EnsureSuccessStatusCode();
        var afterReadAll = await client.GetFromJsonAsync<JsonElement>("/api/alerts?unreadOnly=true");
        Assert.Equal(0, afterReadAll.GetProperty("unreadCount").GetInt32());
        Assert.Equal(0, afterReadAll.GetProperty("items").GetArrayLength());

        var second = await client.PostAsync($"/api/alert-rules/evaluate?teamId={teamId}", null);
        second.EnsureSuccessStatusCode();
        var secondResult = await second.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json);
        Assert.Equal(0, secondResult.GetProperty("deliveriesCreated").GetInt32());

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(2, await verifyDb.AlertDeliveries.CountAsync(item => item.TeamId == teamId));
    }

    [Fact]
    public async Task Website_alerts_have_per_user_read_state_and_employee_shop_scope()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        const string password = "AlertWebsitePassword123!";
        var (teamId, _, adminId) = await SeedUserAsync($"web-admin-{suffix}", UserRole.TeamAdmin, password);
        var (_, employeeAEmail, employeeAId) = await SeedUserAsync($"web-a-{suffix}", UserRole.Employee, password, teamId);
        var (_, employeeBEmail, employeeBId) = await SeedUserAsync($"web-b-{suffix}", UserRole.Employee, password, teamId);
        Guid alertAId;
        Guid alertBId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var accountA = new EbayAccount
            {
                Id = Guid.NewGuid(), TeamId = teamId, Environment = "Sandbox", EbayUserId = $"alert-a-{suffix}",
                StoreName = "Cửa hàng A", EncryptedAccessToken = "protected", EncryptedRefreshToken = "protected",
                AccessTokenExpiresAt = DateTimeOffset.UtcNow.AddHours(1), Status = EbayAccountStatus.Active,
                ConnectedAt = DateTimeOffset.UtcNow, ConnectedByUserId = adminId
            };
            var accountB = new EbayAccount
            {
                Id = Guid.NewGuid(), TeamId = teamId, Environment = "Sandbox", EbayUserId = $"alert-b-{suffix}",
                StoreName = "Cửa hàng B", EncryptedAccessToken = "protected", EncryptedRefreshToken = "protected",
                AccessTokenExpiresAt = DateTimeOffset.UtcNow.AddHours(1), Status = EbayAccountStatus.Active,
                ConnectedAt = DateTimeOffset.UtcNow, ConnectedByUserId = adminId
            };
            db.EbayAccounts.AddRange(accountA, accountB);
            db.EbayAccountAssignments.AddRange(
                new EbayAccountAssignment { Id = Guid.NewGuid(), EbayAccountId = accountA.Id, UserId = employeeAId, AssignedByUserId = adminId },
                new EbayAccountAssignment { Id = Guid.NewGuid(), EbayAccountId = accountB.Id, UserId = employeeBId, AssignedByUserId = adminId });
            alertAId = Guid.NewGuid();
            alertBId = Guid.NewGuid();
            db.AlertDeliveries.AddRange(
                WebsiteAlert(alertAId, teamId, accountA.Id, "Cảnh báo cửa hàng A"),
                WebsiteAlert(alertBId, teamId, accountB.Id, "Cảnh báo cửa hàng B"));
            await db.SaveChangesAsync();
        }

        var employeeA = await AuthenticatedClientAsync(employeeAEmail, password);
        var listA = await employeeA.GetFromJsonAsync<JsonElement>("/api/alerts");
        Assert.Equal(1, listA.GetProperty("unreadCount").GetInt32());
        Assert.Equal(alertAId, listA.GetProperty("items")[0].GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.NotFound, (await employeeA.PutAsync($"/api/alerts/{alertBId}/read", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await employeeA.PutAsync($"/api/alerts/{alertAId}/read", null)).StatusCode);

        var employeeB = await AuthenticatedClientAsync(employeeBEmail, password);
        var listB = await employeeB.GetFromJsonAsync<JsonElement>("/api/alerts");
        Assert.Equal(1, listB.GetProperty("unreadCount").GetInt32());
        Assert.Equal(alertBId, listB.GetProperty("items")[0].GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Sync_failure_rule_uses_consecutive_failure_sequence_and_deduplicates()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        const string password = "AlertSyncPassword123!";
        var (teamId, email, adminId) = await SeedUserAsync($"sync-{suffix}", UserRole.TeamAdmin, password);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var accountId = Guid.NewGuid();
            db.EbayAccounts.Add(new EbayAccount
            {
                Id = accountId, TeamId = teamId, Environment = "Sandbox", EbayUserId = $"sync-{suffix}",
                StoreName = "Cửa hàng lỗi sync", EncryptedAccessToken = "protected", EncryptedRefreshToken = "protected",
                AccessTokenExpiresAt = DateTimeOffset.UtcNow.AddHours(1), Status = EbayAccountStatus.Active,
                ConnectedAt = DateTimeOffset.UtcNow, ConnectedByUserId = adminId
            });
            db.SyncCheckpoints.Add(new SyncCheckpoint
            {
                Id = Guid.NewGuid(), EbayAccountId = accountId, JobName = "orders", ConsecutiveFailures = 3,
                FailureSequenceStartedAt = DateTimeOffset.UtcNow.AddMinutes(-15), LastFailedAt = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync();
        }

        var client = await AuthenticatedClientAsync(email, password);
        var create = await client.PostAsJsonAsync("/api/alert-rules", new
        {
            teamId, eventKey = "shop.sync_failed", thresholdCount = 3, channel = "InApp", isActive = true
        });
        create.EnsureSuccessStatusCode();
        var first = await client.PostAsync($"/api/alert-rules/evaluate?teamId={teamId}", null);
        first.EnsureSuccessStatusCode();
        Assert.Equal(1, (await first.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json)).GetProperty("deliveriesCreated").GetInt32());

        var second = await client.PostAsync($"/api/alert-rules/evaluate?teamId={teamId}", null);
        second.EnsureSuccessStatusCode();
        Assert.Equal(0, (await second.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json)).GetProperty("deliveriesCreated").GetInt32());
    }

    private static AlertDelivery WebsiteAlert(Guid id, Guid teamId, Guid accountId, string title) => new()
    {
        Id = id,
        TeamId = teamId,
        AlertRuleId = Guid.NewGuid(),
        EventKey = "shop.disconnected",
        Channel = AlertChannel.InApp,
        DedupeKey = $"website:{id}",
        Title = title,
        Message = title,
        TargetUrl = $"/ebay-accounts?shopId={accountId}",
        LinkedEntityType = nameof(EbayAccount),
        LinkedEntityId = accountId,
        DetectedAt = DateTimeOffset.UtcNow,
        UpdatedAt = DateTimeOffset.UtcNow
    };

    private async Task<HttpClient> AuthenticatedClientAsync(string email, string password)
    {
        var client = _factory.CreateClient();
        var token = await TestAuth.LoginAsync(client, email, password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private async Task<(Guid TeamId, string Email, Guid UserId)> SeedUserAsync(
        string suffix,
        UserRole role,
        string password,
        Guid? existingTeamId = null)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
        var teamId = existingTeamId ?? Guid.NewGuid();
        if (existingTeamId is null)
        {
            db.Teams.Add(new Team { Id = teamId, Name = $"Alert Team {suffix}", IsActive = true });
        }

        var user = new User
        {
            Id = Guid.NewGuid(),
            TeamId = teamId,
            Email = $"alert-{role.ToString().ToLowerInvariant()}-{suffix}@example.com",
            DisplayName = $"Alert {role}",
            Role = role,
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow
        };
        user.PasswordHash = hasher.HashPassword(user, password);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return (teamId, user.Email, user.Id);
    }
}

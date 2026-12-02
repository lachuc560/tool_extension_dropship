using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Common.Security;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

public class AccountHealthTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public AccountHealthTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Health_report_uses_real_account_signals_and_employee_scope()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        const string password = "HealthCheckPassword123!";
        string adminEmail;
        string employeeEmail;
        Guid assignedAccountId;
        Guid hiddenAccountId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
            var protector = scope.ServiceProvider.GetRequiredService<ITokenProtector>();
            var team = new Team { Id = Guid.NewGuid(), Name = $"Health {suffix}", IsActive = true };
            db.Teams.Add(team);

            var admin = User(team.Id, $"health-admin-{suffix}@example.com", UserRole.TeamAdmin, password, hasher);
            var employee = User(team.Id, $"health-employee-{suffix}@example.com", UserRole.Employee, password, hasher);
            db.Users.AddRange(admin, employee);
            adminEmail = admin.Email;
            employeeEmail = employee.Email;

            var assigned = Account(team.Id, admin.Id, $"assigned-{suffix}", protector, EbayAccountStatus.Active);
            assigned.RefreshTokenExpiresAt = DateTimeOffset.UtcNow.AddDays(4);
            assigned.LastSyncedAt = DateTimeOffset.UtcNow.AddMinutes(-5);
            assigned.OnHoldFunds = 72.50m;
            assigned.FundsCurrency = "USD";
            var hidden = Account(team.Id, admin.Id, $"hidden-{suffix}", protector, EbayAccountStatus.NeedsReconnect);
            hidden.RefreshTokenExpiresAt = DateTimeOffset.UtcNow.AddMonths(8);
            hidden.LastSyncedAt = DateTimeOffset.UtcNow.AddHours(-2);
            hidden.LastError = "sync failed";
            db.EbayAccounts.AddRange(assigned, hidden);
            db.EbayAccountAssignments.Add(new EbayAccountAssignment
            {
                Id = Guid.NewGuid(),
                EbayAccountId = assigned.Id,
                UserId = employee.Id,
                AssignedAt = DateTimeOffset.UtcNow
            });
            db.EbayOrders.Add(new EbayOrder
            {
                Id = Guid.NewGuid(),
                TeamId = team.Id,
                EbayAccountId = assigned.Id,
                EbayOrderId = $"hold-{suffix}",
                Currency = "USD",
                OrderDate = DateTimeOffset.UtcNow.AddDays(-1),
                PaymentHoldReason = "New seller hold"
            });
            await db.SaveChangesAsync();
            assignedAccountId = assigned.Id;
            hiddenAccountId = hidden.Id;
        }

        var adminClient = await ClientAsync(adminEmail, password);
        var adminReport = await adminClient.GetFromJsonAsync<JsonElement>("/api/account-health");
        Assert.Equal(2, adminReport.GetProperty("total").GetInt32());
        Assert.Equal(2, adminReport.GetProperty("critical").GetInt32());
        Assert.Equal(1, adminReport.GetProperty("tokenExpiring30Days").GetInt32());
        var assignedRow = adminReport.GetProperty("accounts").EnumerateArray().Single(row => row.GetProperty("id").GetGuid() == assignedAccountId);
        Assert.Equal(1, assignedRow.GetProperty("holdOrders").GetInt32());
        Assert.Equal("Critical", assignedRow.GetProperty("riskLevel").GetString());
        Assert.Equal(72.50m, adminReport.GetProperty("holdsByCurrency")[0].GetProperty("amount").GetDecimal());

        var employeeClient = await ClientAsync(employeeEmail, password);
        var employeeReport = await employeeClient.GetFromJsonAsync<JsonElement>("/api/account-health");
        Assert.Equal(1, employeeReport.GetProperty("total").GetInt32());
        var visibleIds = employeeReport.GetProperty("accounts").EnumerateArray().Select(row => row.GetProperty("id").GetGuid()).ToList();
        Assert.Contains(assignedAccountId, visibleIds);
        Assert.DoesNotContain(hiddenAccountId, visibleIds);
    }

    private async Task<HttpClient> ClientAsync(string email, string password)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await TestAuth.LoginAsync(client, email, password));
        return client;
    }

    private static User User(Guid teamId, string email, UserRole role, string password, IPasswordHasher<User> hasher)
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            TeamId = teamId,
            Email = email,
            DisplayName = role.ToString(),
            Role = role,
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow
        };
        user.PasswordHash = hasher.HashPassword(user, password);
        return user;
    }

    private static EbayAccount Account(Guid teamId, Guid userId, string name, ITokenProtector protector, EbayAccountStatus status) => new()
    {
        Id = Guid.NewGuid(),
        TeamId = teamId,
        Environment = "Sandbox",
        EbayUserId = name,
        StoreName = name,
        EncryptedAccessToken = protector.Protect("access"),
        EncryptedRefreshToken = protector.Protect("refresh"),
        AccessTokenExpiresAt = DateTimeOffset.UtcNow.AddHours(1),
        Status = status,
        ConnectedAt = DateTimeOffset.UtcNow,
        ConnectedByUserId = userId
    };
}

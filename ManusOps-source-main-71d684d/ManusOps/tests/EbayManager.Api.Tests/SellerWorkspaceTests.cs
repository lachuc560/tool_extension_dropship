using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace EbayManager.Api.Tests;

public class SellerWorkspaceTests(CustomWebAppFactory factory) : IClassFixture<CustomWebAppFactory>
{
    [Fact]
    public async Task Tasks_directory_and_extension_keys_follow_the_account_across_reads_and_writes()
    {
        using var admin = await Login(CustomWebAppFactory.AdminEmail, CustomWebAppFactory.AdminPassword);
        var team = await CreateId(admin, "/api/teams", new { name = $"Seller test {Guid.NewGuid():N}" });
        var otherTeam = await CreateId(admin, "/api/teams", new { name = $"Other team {Guid.NewGuid():N}" });
        var (firstId, first) = await CreateAccount(admin, team, "Employee");
        var (secondId, second) = await CreateAccount(admin, team, "Employee");
        var (_, manager) = await CreateAccount(admin, team, "TeamAdmin");
        using var sellerA = first;
        using var sellerB = second;
        using var teamAdmin = manager;

        var taskA = await CreateId(sellerA, "/api/tasks", new { title = "Seller A task" });
        var taskB = await CreateId(sellerB, "/api/tasks", new { title = "Seller B task" });
        var otherTask = await CreateId(admin, "/api/tasks", new { teamId = otherTeam, title = "Other team task" });

        Assert.Equal(new[] { taskA }, await Ids(sellerA, "/api/tasks"));
        Assert.Equal(new[] { taskB }, await Ids(sellerB, "/api/tasks"));
        Assert.Equal(new[] { firstId }, await Ids(sellerA, "/api/users"));
        Assert.Equal(HttpStatusCode.NotFound, (await sellerA.GetAsync($"/api/users/{secondId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await sellerB.PutAsJsonAsync($"/api/tasks/{taskA}", new { title = "Changed" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await sellerA.PutAsJsonAsync($"/api/tasks/{taskA}", new { assigneeUserId = secondId })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await sellerA.GetAsync("/api/audit-logs")).StatusCode);

        var keyB = await CreateId(admin, "/api/api-keys", new { teamId = team, ownerUserId = secondId, name = "Seller B" });
        Assert.Equal(HttpStatusCode.Forbidden, (await sellerA.GetAsync("/api/api-keys")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await sellerA.PostAsync($"/api/api-keys/{keyB}/revoke", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await teamAdmin.GetAsync("/api/api-keys")).StatusCode);
        Assert.Contains(keyB, await Ids(admin, "/api/api-keys"));
        var teamTasks = await Ids(teamAdmin, "/api/tasks");
        Assert.Contains(taskA, teamTasks);
        Assert.Contains(taskB, teamTasks);
        Assert.DoesNotContain(otherTask, teamTasks);
        Assert.Equal(HttpStatusCode.NotFound, (await teamAdmin.PutAsJsonAsync($"/api/tasks/{otherTask}", new { title = "Changed" })).StatusCode);
        var allTasks = await Ids(admin, "/api/tasks");
        Assert.Contains(taskA, allTasks);
        Assert.Contains(taskB, allTasks);
        Assert.Contains(otherTask, allTasks);
        (await admin.PutAsJsonAsync($"/api/tasks/{taskA}", new { assigneeUserId = secondId })).EnsureSuccessStatusCode();
        Assert.DoesNotContain(taskA, await Ids(sellerA, "/api/tasks"));
        Assert.Contains(taskA, await Ids(sellerB, "/api/tasks"));
    }

    private static async Task<Guid[]> Ids(HttpClient client, string path)
    {
        var rows = await client.GetFromJsonAsync<JsonElement[]>(path);
        return rows!.Select(row => row.GetProperty("id").GetGuid()).ToArray();
    }

    private static async Task<Guid> CreateId(HttpClient client, string path, object request)
    {
        using var response = await client.PostAsJsonAsync(path, request);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private async Task<(Guid, HttpClient)> CreateAccount(HttpClient admin, Guid teamId, string role)
    {
        var email = $"{Guid.NewGuid():N}@test.local";
        const string password = "Workspace-Test123!";
        var id = await CreateId(admin, "/api/users", new { email, password, displayName = role, role, teamId });
        return (id, await Login(email, password));
    }

    private async Task<HttpClient> Login(string email, string password)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await TestAuth.LoginAsync(client, email, password));
        return client;
    }
}

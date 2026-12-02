using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Features.Orders;
using EbayManager.Api.Integrations.Ebay;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

public class RbacAndTasksTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;
    private static readonly JsonSerializerOptions Json = TestAuth.Json;

    public RbacAndTasksTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Accountant_sees_team_wide_but_cannot_operate()
    {
        var (adminClient, teamId, productId, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var email = $"ketoan-{Guid.NewGuid():N}@test.local";
        var created = await adminClient.PostAsJsonAsync("/api/users", new
        {
            email,
            password = "KeToan12345!",
            displayName = "Kế toán A",
            role = "Accountant",
            teamId
        });
        created.EnsureSuccessStatusCode();

        // Seed một đơn qua sync
        var orderId = $"rbac-{Guid.NewGuid():N}";
        _factory.FakeSell.AddOrders(new RemoteOrder
        {
            OrderId = orderId, Total = 15m, PaymentStatus = "PAID", FulfillmentStatus = "NOT_STARTED",
            CreationDate = DateTimeOffset.UtcNow.AddMinutes(-10), LastModified = DateTimeOffset.UtcNow.AddMinutes(-5)
        });
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var account = await db.EbayAccounts.FirstAsync(a => a.Id == accountId);
            await scope.ServiceProvider.GetRequiredService<OrderService>().SyncAccountAsync(account, CancellationToken.None);
        }

        var accountant = _factory.CreateClient();
        var token = await TestAuth.LoginAsync(accountant, email, "KeToan12345!");
        accountant.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        // Xem team-wide: thấy đơn dù không được gán store nào
        var orders = await accountant.GetFromJsonAsync<JsonElement>("/api/orders");
        var order = orders.EnumerateArray().First(o => o.GetProperty("ebayOrderId").GetString() == orderId);
        var orderGuid = order.GetProperty("id").GetGuid();

        // Read-only vận hành: đổi pipeline → 403
        var forbidden = await accountant.PutAsJsonAsync($"/api/orders/{orderGuid}/pipeline", new { status = "Queued" });
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        // Tài chính: được xem + nhập COGS
        var cogsList = await accountant.GetAsync($"/api/products/{productId}/cogs");
        Assert.Equal(HttpStatusCode.OK, cogsList.StatusCode);
        var cogsCreate = await accountant.PostAsJsonAsync($"/api/products/{productId}/cogs", new { costPrice = 3.5m });
        Assert.Equal(HttpStatusCode.OK, cogsCreate.StatusCode);

        // Không tạo listing
        var listing = await accountant.PostAsJsonAsync("/api/listings", new { productId, ebayAccountId = accountId, categoryId = "1", itemLocation = "US" });
        Assert.Equal(HttpStatusCode.Forbidden, listing.StatusCode);
    }

    [Fact]
    public async Task Employee_blocked_from_finance_and_staff_analytics()
    {
        var (adminClient, teamId, productId, _) = await TestAuth.SeedListingContextAsync(_factory);
        var email = $"nv-{Guid.NewGuid():N}@test.local";
        (await adminClient.PostAsJsonAsync("/api/users", new
        {
            email, password = "NhanVien12345!", displayName = "Nhân viên B", role = "Employee", teamId
        })).EnsureSuccessStatusCode();

        var employee = _factory.CreateClient();
        var token = await TestAuth.LoginAsync(employee, email, "NhanVien12345!");
        employee.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        Assert.Equal(HttpStatusCode.Forbidden, (await employee.GetAsync($"/api/products/{productId}/cogs")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.PostAsJsonAsync($"/api/products/{productId}/cogs", new { costPrice = 1m })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.GetAsync("/api/analytics/staff?days=30")).StatusCode);

        // Admin thì xem được hiệu suất
        var staff = await adminClient.GetFromJsonAsync<JsonElement>("/api/analytics/staff?days=30");
        Assert.True(staff.GetProperty("rows").GetArrayLength() >= 1);
    }

    [Fact]
    public async Task User_update_guards_role_and_self_deactivation()
    {
        var (adminClient, teamId, _, _) = await TestAuth.SeedListingContextAsync(_factory);
        var email = $"up-{Guid.NewGuid():N}@test.local";
        var created = await adminClient.PostAsJsonAsync("/api/users", new
        {
            email, password = "UserUpdate123!", displayName = "User C", role = "Employee", teamId
        });
        created.EnsureSuccessStatusCode();
        var userId = (await created.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("id").GetGuid();

        // Đổi role + vô hiệu hóa
        var updated = await adminClient.PutAsJsonAsync($"/api/users/{userId}", new { role = "TeamAdmin", isActive = false });
        updated.EnsureSuccessStatusCode();
        var body = await updated.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Equal("TeamAdmin", body.GetProperty("role").GetString());
        Assert.False(body.GetProperty("isActive").GetBoolean());

        // Không tự vô hiệu hóa chính mình
        var me = await adminClient.GetFromJsonAsync<JsonElement>("/api/auth/me");
        var selfOff = await adminClient.PutAsJsonAsync($"/api/users/{me.GetProperty("id").GetGuid()}", new { isActive = false });
        Assert.Equal(HttpStatusCode.Conflict, selfOff.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.True(await db.AuditLogs.AnyAsync(a => a.Action == "user.update" && a.EntityId == userId.ToString()));
    }

    [Fact]
    public async Task Tasks_crud_mine_filter_and_done()
    {
        var (client, teamId, _, _) = await TestAuth.SeedListingContextAsync(_factory);
        var me = await client.GetFromJsonAsync<JsonElement>("/api/auth/me");
        var myId = me.GetProperty("id").GetGuid();

        var created = await client.PostAsJsonAsync("/api/tasks", new
        {
            teamId,
            title = "Kiểm tra đơn quá hạn shop A",
            type = "Manual",
            assigneeUserId = myId,
            deadline = DateTimeOffset.UtcNow.AddHours(6)
        });
        created.EnsureSuccessStatusCode();
        var taskId = (await created.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("id").GetGuid();

        var mine = await client.GetFromJsonAsync<JsonElement>("/api/tasks?mine=true&status=Open");
        Assert.Contains(mine.EnumerateArray(), t => t.GetProperty("id").GetGuid() == taskId);

        var done = await client.PutAsJsonAsync($"/api/tasks/{taskId}", new { status = "Done" });
        done.EnsureSuccessStatusCode();
        var doneBody = await done.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Equal("Done", doneBody.GetProperty("status").GetString());
        Assert.NotEqual(JsonValueKind.Null, doneBody.GetProperty("completedAt").ValueKind);

        var openAfter = await client.GetFromJsonAsync<JsonElement>("/api/tasks?mine=true&status=Open");
        Assert.DoesNotContain(openAfter.EnumerateArray(), t => t.GetProperty("id").GetGuid() == taskId);

        var invalidTitle = await client.PostAsJsonAsync("/api/tasks", new { teamId, title = "x" });
        Assert.Equal(HttpStatusCode.BadRequest, invalidTitle.StatusCode);
    }

    [Fact]
    public async Task Task_handoff_requires_context_and_result_before_completion()
    {
        var (client, teamId, _, _) = await TestAuth.SeedListingContextAsync(_factory);

        var missingContext = await client.PostAsJsonAsync("/api/tasks", new
        {
            teamId,
            title = "Kiểm tra đơn #123",
            type = "OrderIssue"
        });
        Assert.Equal(HttpStatusCode.BadRequest, missingContext.StatusCode);

        var created = await client.PostAsJsonAsync("/api/tasks", new
        {
            teamId,
            title = "Kiểm tra đơn #123",
            description = "Khách báo đơn chưa được sản xuất, cần kiểm tra lại với xưởng.",
            type = "OrderIssue",
            priority = "High",
            linkedEntityType = "Order",
            linkedEntityId = Guid.NewGuid(),
            linkedEntityReference = "Đơn #123 · shop-a"
        });
        created.EnsureSuccessStatusCode();
        var body = await created.Content.ReadFromJsonAsync<JsonElement>(Json);
        var taskId = body.GetProperty("id").GetGuid();
        Assert.Equal("Fulfillment", body.GetProperty("department").GetString());
        Assert.Equal("High", body.GetProperty("priority").GetString());
        Assert.Equal("OrderIssue", body.GetProperty("type").GetString());
        Assert.NotEqual(JsonValueKind.Null, body.GetProperty("createdByUserId").ValueKind);

        var started = await client.PutAsJsonAsync($"/api/tasks/{taskId}", new { status = "InProgress" });
        started.EnsureSuccessStatusCode();

        var doneWithoutResult = await client.PutAsJsonAsync($"/api/tasks/{taskId}", new { status = "Done" });
        Assert.Equal(HttpStatusCode.BadRequest, doneWithoutResult.StatusCode);

        var done = await client.PutAsJsonAsync($"/api/tasks/{taskId}", new
        {
            status = "Done",
            resultNote = "Xưởng đã nhận file, dự kiến hoàn tất trong 24 giờ."
        });
        done.EnsureSuccessStatusCode();
        var doneBody = await done.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Equal("Done", doneBody.GetProperty("status").GetString());
        Assert.Contains("24 giờ", doneBody.GetProperty("resultNote").GetString());

        var fulfillment = await client.GetFromJsonAsync<JsonElement>("/api/tasks?department=Fulfillment");
        Assert.Contains(fulfillment.EnumerateArray(), row => row.GetProperty("id").GetGuid() == taskId);

        var createdByMe = await client.GetFromJsonAsync<JsonElement>("/api/tasks?scope=created");
        Assert.Contains(createdByMe.EnumerateArray(), row => row.GetProperty("id").GetGuid() == taskId);
    }

    [Fact]
    public async Task Team_rename_and_duplicate_guard()
    {
        var (client, teamId, _, _) = await TestAuth.SeedListingContextAsync(_factory);
        var newName = $"Team đổi tên {Guid.NewGuid():N}"[..24];
        var renamed = await client.PutAsJsonAsync($"/api/teams/{teamId}", new { name = newName });
        renamed.EnsureSuccessStatusCode();
        Assert.Equal(newName, (await renamed.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("name").GetString());

        var second = await client.PostAsJsonAsync("/api/teams", new { name = $"Team B {Guid.NewGuid():N}"[..20] });
        second.EnsureSuccessStatusCode();
        var secondId = (await second.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("id").GetGuid();
        var duplicate = await client.PutAsJsonAsync($"/api/teams/{secondId}", new { name = newName });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
    }
}

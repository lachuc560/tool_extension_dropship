using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Features.Inbox;
using EbayManager.Api.Integrations.Ebay;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

public class ChatCskhTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;
    private static readonly JsonSerializerOptions Json = TestAuth.Json;

    public ChatCskhTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Sla_state_flow_inbound_reply_inbound()
    {
        var (client, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var conv = $"sla-{Guid.NewGuid():N}";
        var firstAt = DateTimeOffset.UtcNow.AddHours(-1);
        _factory.FakeSell.AddMessage(new RemoteMessage
        {
            ConversationId = conv, MessageId = $"{conv}-m1", BuyerUsername = "sla_buyer",
            ItemId = "item-9", Body = "Where is my order?", SentAt = firstAt
        });
        await SyncAsync(accountId);

        var list = await client.GetFromJsonAsync<JsonElement>("/api/inbox");
        var row = list.EnumerateArray().First(c => c.GetProperty("buyerUsername").GetString() == "sla_buyer");
        var id = row.GetProperty("id").GetGuid();
        Assert.Equal("Open", row.GetProperty("state").GetString());
        Assert.True(row.GetProperty("awaitingReply").GetBoolean());
        Assert.Equal(firstAt.AddHours(InboxService.ReplySlaHours), row.GetProperty("replyDueAt").GetDateTimeOffset(), TimeSpan.FromSeconds(2));

        // Trả lời → gửi eBay, state chuyển WaitingBuyer, hết chờ phản hồi, có tên người gửi
        var sendCallsBefore = _factory.FakeSell.SendMessageCalls;
        var replied = await client.PostAsJsonAsync($"/api/inbox/{id}/reply", new { body = "We shipped it today!" });
        replied.EnsureSuccessStatusCode();
        var thread = await replied.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Equal(sendCallsBefore + 1, _factory.FakeSell.SendMessageCalls);
        Assert.Equal("WaitingBuyer", thread.GetProperty("state").GetString());
        Assert.False(thread.GetProperty("awaitingReply").GetBoolean());
        var outbound = thread.GetProperty("messages").EnumerateArray().First(m => m.GetProperty("direction").GetString() == "Outbound");
        Assert.False(string.IsNullOrWhiteSpace(outbound.GetProperty("senderName").GetString()));

        // Đánh dấu Done rồi khách nhắn tiếp → tự mở lại Open + chờ phản hồi
        var done = await client.PutAsJsonAsync($"/api/inbox/{id}/state", new { state = "Done" });
        done.EnsureSuccessStatusCode();
        _factory.FakeSell.AddMessage(new RemoteMessage
        {
            ConversationId = conv, MessageId = $"{conv}-m2", BuyerUsername = "sla_buyer",
            ItemId = "item-9", Body = "Thanks, one more question…", SentAt = DateTimeOffset.UtcNow
        });
        await SyncAsync(accountId);
        var after = await client.GetFromJsonAsync<JsonElement>($"/api/inbox/{id}");
        Assert.Equal("Open", after.GetProperty("state").GetString());
        Assert.True(after.GetProperty("awaitingReply").GetBoolean());
    }

    [Fact]
    public async Task Assign_note_and_invalid_state()
    {
        var (client, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var conv = $"note-{Guid.NewGuid():N}";
        _factory.FakeSell.AddMessage(new RemoteMessage
        {
            ConversationId = conv, MessageId = $"{conv}-m1", BuyerUsername = "note_buyer",
            Body = "hello", SentAt = DateTimeOffset.UtcNow.AddMinutes(-5)
        });
        await SyncAsync(accountId);
        var list = await client.GetFromJsonAsync<JsonElement>("/api/inbox");
        var id = list.EnumerateArray().First(c => c.GetProperty("buyerUsername").GetString() == "note_buyer").GetProperty("id").GetGuid();

        var admin = await client.GetFromJsonAsync<JsonElement>("/api/auth/me");
        var assigned = await client.PutAsJsonAsync($"/api/inbox/{id}/assignee", new { assigneeUserId = admin.GetProperty("id").GetGuid() });
        assigned.EnsureSuccessStatusCode();
        Assert.False(string.IsNullOrWhiteSpace((await assigned.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("assigneeName").GetString()));

        var unknownAssignee = await client.PutAsJsonAsync($"/api/inbox/{id}/assignee", new { assigneeUserId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.BadRequest, unknownAssignee.StatusCode);

        // Ghi chú nội bộ: KHÔNG gọi eBay, xuất hiện trong thread với direction Note
        var sendCallsBefore = _factory.FakeSell.SendMessageCalls;
        var noted = await client.PostAsJsonAsync($"/api/inbox/{id}/notes", new { body = "Khách VIP — ưu tiên xử lý" });
        noted.EnsureSuccessStatusCode();
        Assert.Equal(sendCallsBefore, _factory.FakeSell.SendMessageCalls);
        var thread = await noted.Content.ReadFromJsonAsync<JsonElement>(Json);
        var note = thread.GetProperty("messages").EnumerateArray().First(m => m.GetProperty("direction").GetString() == "Note");
        Assert.Equal("Khách VIP — ưu tiên xử lý", note.GetProperty("body").GetString());
        // Note không tính là trả lời khách — vẫn chờ phản hồi
        Assert.True(thread.GetProperty("awaitingReply").GetBoolean());

        var invalidState = await client.PutAsJsonAsync($"/api/inbox/{id}/state", new { state = "SaiTrangThai" });
        Assert.Equal(HttpStatusCode.BadRequest, invalidState.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.True(await db.AuditLogs.AnyAsync(a => a.Action == "conversation.assign" && a.EntityId == id.ToString()));
        Assert.True(await db.AuditLogs.AnyAsync(a => a.Action == "conversation.note" && a.EntityId == id.ToString()));
    }

    [Fact]
    public async Task Macros_create_list_delete()
    {
        var client = _factory.CreateClient();
        var token = await TestAuth.LoginAsync(client, CustomWebAppFactory.AdminEmail, CustomWebAppFactory.AdminPassword);
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        var teams = await client.GetFromJsonAsync<JsonElement>("/api/teams");
        var teamId = teams[0].GetProperty("id").GetGuid();

        var name = $"Tracking {Guid.NewGuid():N}"[..20];
        var created = await client.PostAsJsonAsync("/api/macros", new
        {
            teamId,
            name,
            body = "Chào {buyer_name}, đơn {order_id} của bạn đã được gửi. Cảm ơn bạn!"
        });
        created.EnsureSuccessStatusCode();
        var macroId = (await created.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("id").GetGuid();

        var listed = await client.GetFromJsonAsync<JsonElement>("/api/macros");
        Assert.Contains(listed.EnumerateArray(), m => m.GetProperty("id").GetGuid() == macroId);

        var invalid = await client.PostAsJsonAsync("/api/macros", new { teamId, name = "x", body = "" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        var deleted = await client.DeleteAsync($"/api/macros/{macroId}");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        var afterDelete = await client.GetFromJsonAsync<JsonElement>("/api/macros");
        Assert.DoesNotContain(afterDelete.EnumerateArray(), m => m.GetProperty("id").GetGuid() == macroId);
    }

    private async Task SyncAsync(Guid accountId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var account = await db.EbayAccounts.FirstAsync(a => a.Id == accountId);
        var inbox = scope.ServiceProvider.GetRequiredService<InboxService>();
        await inbox.SyncAccountAsync(account, CancellationToken.None);
    }
}

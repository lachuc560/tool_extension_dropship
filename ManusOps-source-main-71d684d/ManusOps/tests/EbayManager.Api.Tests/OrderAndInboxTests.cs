using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Features.Inbox;
using EbayManager.Api.Features.Orders;
using EbayManager.Api.Integrations.Ebay;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

public class OrderAndInboxTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public OrderAndInboxTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Order_sync_paginates_and_deduplicates()
    {
        var (client, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        _factory.FakeSell.AddOrders(
            Order("ord-1", "a"),
            Order("ord-2", "b"),
            Order("ord-3", "c"),
            Order("ord-1", "a"));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var account = await db.EbayAccounts.FirstAsync(a => a.Id == accountId);
            var orders = scope.ServiceProvider.GetRequiredService<OrderService>();
            await orders.SyncAccountAsync(account, CancellationToken.None);
        }

        var list = await client.GetFromJsonAsync<JsonElement>("/api/orders");
        Assert.True(list.GetArrayLength() >= 3);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            // FakeSell dùng chung trong lớp: test khác có thể đã thêm đơn giả trước đó, nên chỉ đếm đúng 3 mã của test này
            // (ord-1 lặp hai lần phải khử trùng còn một).
            string[] mine = ["ord-1", "ord-2", "ord-3"];
            var count = await db.EbayOrders.CountAsync(o => o.EbayAccountId == accountId && mine.Contains(o.EbayOrderId));
            Assert.Equal(3, count);
            var lines = await db.EbayOrderLines.CountAsync(l => l.Order.EbayAccountId == accountId && mine.Contains(l.Order.EbayOrderId));
            Assert.Equal(3, lines);
            var checkpoint = await db.SyncCheckpoints.FirstAsync(c => c.EbayAccountId == accountId && c.JobName == OrderService.JobName);
            Assert.NotNull(checkpoint.CursorTime);
        }
    }

    [Fact]
    public async Task Order_sync_first_import_maps_fulfilled_to_shipped_and_resync_keeps_manual_pipeline()
    {
        var (_, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var fulfilled = Order("ord-shipped-1", "d");
        fulfilled.FulfillmentStatus = "FULFILLED";
        _factory.FakeSell.AddOrders(fulfilled, Order("ord-fresh-1", "e"));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var account = await db.EbayAccounts.FirstAsync(a => a.Id == accountId);
            await scope.ServiceProvider.GetRequiredService<OrderService>().SyncAccountAsync(account, CancellationToken.None);
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var shipped = await db.EbayOrders.FirstAsync(o => o.EbayOrderId == "ord-shipped-1");
            var fresh = await db.EbayOrders.FirstAsync(o => o.EbayOrderId == "ord-fresh-1");
            Assert.Equal(Entities.OrderPipelineStatus.Shipped, shipped.PipelineStatus);
            Assert.Equal(Entities.OrderPipelineStatus.Unprocessed, fresh.PipelineStatus);

            // Kế toán/nhân viên chuyển tay → re-sync không được ghi đè
            shipped.PipelineStatus = Entities.OrderPipelineStatus.Completed;
            await db.SaveChangesAsync();
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var account = await db.EbayAccounts.FirstAsync(a => a.Id == accountId);
            await scope.ServiceProvider.GetRequiredService<OrderService>().SyncAccountAsync(account, CancellationToken.None);
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var shipped = await db.EbayOrders.FirstAsync(o => o.EbayOrderId == "ord-shipped-1");
            Assert.Equal(Entities.OrderPipelineStatus.Completed, shipped.PipelineStatus);
        }
    }

    [Fact]
    public async Task Webhook_rejects_unverified_payload()
    {
        var client = _factory.CreateClient();
        var payload = TestWebhookSigner.InboxPayload("e1", "m1", "c1", "sam", "sandbox_seller", "hi");
        var unauthorized = await client.PostAsync("/api/webhooks/ebay", new StringContent(payload, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.PreconditionFailed, unauthorized.StatusCode);
        var tokenOnly = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/ebay")
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
        tokenOnly.Headers.Add("X-Ebay-Verification-Token", "test-webhook-token");
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await client.SendAsync(tokenOnly)).StatusCode);
    }

    [Fact]
    public async Task Webhook_event_is_stored_once_and_reply_uses_conversation_id()
    {
        var (client, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        string recipient;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var account = await db.EbayAccounts.FirstAsync(a => a.Id == accountId);
            account.Username = $"seller-{accountId:N}"[..20];
            await db.SaveChangesAsync();
            recipient = account.Username!;
        }

        var payload = TestWebhookSigner.InboxPayload("evt-unique", "msg-1", "conv-99", "sam", recipient, "Is this available?");
        async Task<HttpResponseMessage> PostInbox(string json)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/ebay")
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
            request.Headers.TryAddWithoutValidation("X-EBAY-SIGNATURE", TestWebhookSigner.SignHeader(json));
            return await client.SendAsync(request);
        }

        var first = await PostInbox(payload);
        var firstBody = await first.Content.ReadAsStringAsync();
        Assert.True(first.IsSuccessStatusCode, firstBody);
        (await PostInbox(payload)).EnsureSuccessStatusCode();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var ids = await db.WebhookEvents.Select(e => e.EventId).ToListAsync();
            Assert.Contains("evt-unique", ids);
            Assert.Equal(1, await db.InboxMessages.CountAsync(m => m.ExternalMessageId == "msg-1"));
            var conversation = await db.Conversations.SingleAsync(c => c.EbayAccountId == accountId);
            Assert.Equal("conv-99", conversation.ExternalConversationId);
            Assert.Equal("sam", conversation.BuyerUsername);
        }

        var inbox = await client.GetFromJsonAsync<JsonElement>("/api/inbox");
        var conversationId = inbox.EnumerateArray().First(c => c.GetProperty("buyerUsername").GetString() == "sam").GetProperty("id").GetGuid();
        var reply = await client.PostAsJsonAsync($"/api/inbox/{conversationId}/reply", new { body = "Yes, it is available." });
        reply.EnsureSuccessStatusCode();
        Assert.Equal("conv-99", _factory.FakeSell.LastSendConversationId);
        Assert.Equal("Yes, it is available.", _factory.FakeSell.LastSendText);
    }

    [Fact]
    public async Task Webhook_does_not_route_to_the_wrong_shop()
    {
        var (client, _, _, accountA) = await TestAuth.SeedListingContextAsync(_factory);
        Guid accountB;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var protector = scope.ServiceProvider.GetRequiredService<EbayManager.Api.Common.Security.ITokenProtector>();
            var a = await db.EbayAccounts.FirstAsync(x => x.Id == accountA);
            a.Username = "shop-a";
            var other = new EbayManager.Api.Entities.EbayAccount
            {
                Id = Guid.NewGuid(),
                TeamId = a.TeamId,
                Environment = "Sandbox",
                EbayUserId = "seller-b",
                Username = "shop-b",
                StoreName = "Shop B",
                EncryptedAccessToken = protector.Protect("b-access"),
                EncryptedRefreshToken = protector.Protect("b-refresh"),
                AccessTokenExpiresAt = DateTimeOffset.UtcNow.AddHours(2),
                Status = EbayManager.Api.Entities.EbayAccountStatus.Active,
                ConnectedAt = DateTimeOffset.UtcNow.AddMinutes(5)
            };
            db.EbayAccounts.Add(other);
            await db.SaveChangesAsync();
            accountB = other.Id;
        }

        var payload = TestWebhookSigner.InboxPayload("evt-shop-a", "msg-a", "conv-a", "buyer1", "shop-a", "hello A");
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/ebay")
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
        request.Headers.Add("X-EBAY-SIGNATURE", TestWebhookSigner.SignHeader(payload));
        (await client.SendAsync(request)).EnsureSuccessStatusCode();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(1, await db.Conversations.CountAsync(c => c.EbayAccountId == accountA));
            Assert.Equal(0, await db.Conversations.CountAsync(c => c.EbayAccountId == accountB));
        }
    }

    [Fact]
    public async Task Webhook_rejects_legacy_root_payload_without_inventing_ids()
    {
        var client = _factory.CreateClient();
        var legacy = """{"eventId":"evt-legacy","buyerUsername":"sam","message":"hi","itemId":"111"}""";
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/ebay")
        {
            Content = new StringContent(legacy, Encoding.UTF8, "application/json")
        };
        request.Headers.Add("X-EBAY-SIGNATURE", TestWebhookSigner.SignHeader(legacy));
        var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(0, await db.InboxMessages.CountAsync(m => m.ExternalMessageId == "evt-legacy"));
    }

    [Fact]
    public async Task Inbox_poll_paginates_and_does_not_move_checkpoint_until_complete()
    {
        var (client, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        _factory.FakeSell.AddMessage(new RemoteMessage
        {
            ConversationId = "conv-1",
            MessageId = "m-1",
            BuyerUsername = "ann",
            ItemId = "item-1",
            Body = "first",
            SentAt = DateTimeOffset.UtcNow.AddMinutes(-2)
        });
        _factory.FakeSell.AddMessage(new RemoteMessage
        {
            ConversationId = "conv-2",
            MessageId = "m-2",
            BuyerUsername = "bob",
            ItemId = "item-2",
            Body = "second",
            SentAt = DateTimeOffset.UtcNow.AddMinutes(-1)
        });

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var account = await db.EbayAccounts.FirstAsync(a => a.Id == accountId);
            var inbox = scope.ServiceProvider.GetRequiredService<InboxService>();
            await inbox.SyncAccountAsync(account, CancellationToken.None);
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            // Fixture dùng chung giữa các test → chỉ đếm hội thoại của chính test này
            Assert.Equal(2, await db.Conversations.CountAsync(c => c.EbayAccountId == accountId &&
                (c.ExternalConversationId == "conv-1" || c.ExternalConversationId == "conv-2")));
            Assert.Equal(2, await db.InboxMessages.CountAsync(m => m.Conversation.EbayAccountId == accountId &&
                (m.Conversation.ExternalConversationId == "conv-1" || m.Conversation.ExternalConversationId == "conv-2")));
            var checkpoint = await db.SyncCheckpoints.FirstAsync(c => c.EbayAccountId == accountId && c.JobName == InboxService.JobName);
            Assert.NotNull(checkpoint.CursorTime);
        }
    }

    [Fact]
    public async Task Inbox_poll_two_messages_same_new_conversation_creates_one_conversation()
    {
        var (client, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        _factory.FakeSell.AddMessage(new RemoteMessage
        {
            ConversationId = "conv-dup",
            MessageId = "dup-1",
            BuyerUsername = "carol",
            ItemId = "item-9",
            Body = "hello",
            SentAt = DateTimeOffset.UtcNow.AddMinutes(-3)
        });
        _factory.FakeSell.AddMessage(new RemoteMessage
        {
            ConversationId = "conv-dup",
            MessageId = "dup-2",
            BuyerUsername = "carol",
            ItemId = "item-9",
            Body = "any update?",
            SentAt = DateTimeOffset.UtcNow.AddMinutes(-1)
        });

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var account = await db.EbayAccounts.FirstAsync(a => a.Id == accountId);
            var inbox = scope.ServiceProvider.GetRequiredService<InboxService>();
            await inbox.SyncAccountAsync(account, CancellationToken.None);
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(1, await db.Conversations.CountAsync(c => c.EbayAccountId == accountId && c.ExternalConversationId == "conv-dup"));
            Assert.Equal(2, await db.InboxMessages.CountAsync(m => m.Conversation.EbayAccountId == accountId && m.Conversation.ExternalConversationId == "conv-dup"));
        }
    }

    [Fact]
    public async Task Inbox_separates_ebay_system_messages_and_blocks_reply()
    {
        var (client, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        _factory.FakeSell.AddEbayMessage(new RemoteMessage
        {
            ConversationId = "ebay-sys-1",
            MessageId = "sys-m1",
            BuyerUsername = "eBay",
            Body = "Your payouts are on hold",
            SentAt = DateTimeOffset.UtcNow.AddHours(-2)
        });
        _factory.FakeSell.AddMessage(new RemoteMessage
        {
            ConversationId = "member-kind-1",
            MessageId = "member-m1",
            BuyerUsername = "dave",
            ItemId = "item-k",
            Body = "Is this in stock?",
            SentAt = DateTimeOffset.UtcNow.AddHours(-1)
        });

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var account = await db.EbayAccounts.FirstAsync(a => a.Id == accountId);
            await scope.ServiceProvider.GetRequiredService<InboxService>().SyncAccountAsync(account, CancellationToken.None);
        }

        var list = await client.GetFromJsonAsync<JsonElement>("/api/inbox");
        var ebayRow = list.EnumerateArray().First(c => c.GetProperty("buyerUsername").GetString() == "eBay");
        Assert.Equal("Ebay", ebayRow.GetProperty("kind").GetString());
        Assert.Equal("Done", ebayRow.GetProperty("state").GetString());
        Assert.False(ebayRow.GetProperty("awaitingReply").GetBoolean());
        var memberRow = list.EnumerateArray().First(c => c.GetProperty("buyerUsername").GetString() == "dave");
        Assert.Equal("Member", memberRow.GetProperty("kind").GetString());

        var reply = await client.PostAsJsonAsync($"/api/inbox/{ebayRow.GetProperty("id").GetGuid()}/reply", new { body = "hi" });
        Assert.Equal(HttpStatusCode.Conflict, reply.StatusCode);
    }

    [Fact]
    public async Task Ai_reply_returns_draft_without_sending()
    {
        var (client, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        _factory.FakeSell.AddMessage(new RemoteMessage
        {
            ConversationId = "ai-conv-1",
            MessageId = "ai-m1",
            BuyerUsername = "erin",
            ItemId = "item-ai",
            Body = "Where is my order?",
            SentAt = DateTimeOffset.UtcNow.AddMinutes(-30)
        });
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var account = await db.EbayAccounts.FirstAsync(a => a.Id == accountId);
            await scope.ServiceProvider.GetRequiredService<InboxService>().SyncAccountAsync(account, CancellationToken.None);
        }

        var list = await client.GetFromJsonAsync<JsonElement>("/api/inbox");
        var conversationId = list.EnumerateArray().First(c => c.GetProperty("buyerUsername").GetString() == "erin").GetProperty("id").GetGuid();

        var sendsBefore = _factory.FakeSell.SendMessageCalls;
        var suggest = await client.PostAsJsonAsync($"/api/inbox/{conversationId}/ai-reply", new { });
        suggest.EnsureSuccessStatusCode();
        var body = await suggest.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json);
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("reply").GetString()));
        Assert.Contains("chưa gửi", body.GetProperty("label").GetString());
        Assert.Equal(sendsBefore, _factory.FakeSell.SendMessageCalls);
        Assert.True(_factory.FakeAi.ReplyCalls > 0);
    }

    [Fact]
    public async Task Order_sync_stores_zip_image_and_tracking_and_caches_image_lookup()
    {
        _factory.FakeSell.ClearOrdersAndFinance();
        var (client, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var remote = Order("ord-enrich-1", "zipbuyer");
        remote.ShipToPostalCode = "24236-0219";
        remote.ShipToCity = "Castlewood";
        remote.ShipToState = "VA";
        remote.HasFulfillments = true;
        remote.Lines[0].ItemId = "800043115965";
        _factory.FakeSell.AddOrders(remote);
        _factory.FakeSell.ItemImages["800043115965"] = "https://i.ebayimg.com/images/g/abc/s-l500.jpg";
        _factory.FakeSell.Shipments["ord-enrich-1"] =
            [new RemoteShipment { TrackingNumber = "1Z3905640393490128", Carrier = "UPS" }]; // không kê line = phủ cả đơn

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var account = await db.EbayAccounts.FirstAsync(a => a.Id == accountId);
            await scope.ServiceProvider.GetRequiredService<OrderService>().SyncAccountAsync(account, CancellationToken.None);
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var order = await db.EbayOrders.Include(o => o.Lines).FirstAsync(o => o.EbayOrderId == "ord-enrich-1");
            Assert.Equal("24236-0219", order.ShipToPostalCode);
            Assert.Equal("Castlewood", order.ShipToCity);
            Assert.Equal("VA", order.ShipToState);
            var line = Assert.Single(order.Lines);
            Assert.Equal("800043115965", line.ItemId);
            Assert.Equal("https://i.ebayimg.com/images/g/abc/s-l500.jpg", line.ImageUrl);
            Assert.Equal("1Z3905640393490128", line.TrackingNumber);
            Assert.Equal("UPS", line.ShippingCarrier);
        }

        var imageCallsAfterFirst = _factory.FakeSell.ItemImageCalls;

        // Re-sync: line đã có ảnh → không gọi Browse API lần nữa
        remote.LastModified = DateTimeOffset.UtcNow;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var account = await db.EbayAccounts.FirstAsync(a => a.Id == accountId);
            await scope.ServiceProvider.GetRequiredService<OrderService>().SyncAccountAsync(account, CancellationToken.None);
        }

        Assert.Equal(imageCallsAfterFirst, _factory.FakeSell.ItemImageCalls);

        // API list trả các trường mới
        var list = await client.GetFromJsonAsync<JsonElement>("/api/orders");
        var dto = list.EnumerateArray().First(o => o.GetProperty("ebayOrderId").GetString() == "ord-enrich-1");
        Assert.Equal("24236-0219", dto.GetProperty("shipToPostalCode").GetString());
        Assert.Equal("Castlewood", dto.GetProperty("shipToCity").GetString());
        Assert.Equal("VA", dto.GetProperty("shipToState").GetString());
        var lineDto = dto.GetProperty("lines").EnumerateArray().Single();
        Assert.Equal("https://i.ebayimg.com/images/g/abc/s-l500.jpg", lineDto.GetProperty("imageUrl").GetString());
        Assert.Equal("1Z3905640393490128", lineDto.GetProperty("trackingNumber").GetString());
        Assert.Equal("UPS", lineDto.GetProperty("shippingCarrier").GetString());
        _factory.FakeSell.ClearOrdersAndFinance();
    }

    [Fact]
    public async Task Order_sync_survives_browse_api_failure_without_breaking_sync()
    {
        _factory.FakeSell.ClearOrdersAndFinance();
        var (_, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var remote = Order("ord-imgfail-1", "f");
        remote.Lines[0].ItemId = "999999";
        _factory.FakeSell.AddOrders(remote);
        _factory.FakeSell.FailItemImageLookup = true;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var account = await db.EbayAccounts.FirstAsync(a => a.Id == accountId);
            // Browse API hỏng không được làm gãy order sync
            await scope.ServiceProvider.GetRequiredService<OrderService>().SyncAccountAsync(account, CancellationToken.None);
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var order = await db.EbayOrders.Include(o => o.Lines).FirstAsync(o => o.EbayOrderId == "ord-imgfail-1");
            Assert.Null(order.Lines.First().ImageUrl); // thiếu thì để null, không bịa
        }

        _factory.FakeSell.ClearOrdersAndFinance();
    }

    [Fact]
    public async Task Orders_list_returns_matched_settlement_and_payout()
    {
        _factory.FakeSell.ClearOrdersAndFinance();
        var (client, teamId, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        _factory.FakeSell.AddOrders(Order("ord-payout-1", "p"));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var account = await db.EbayAccounts.FirstAsync(a => a.Id == accountId);
            await scope.ServiceProvider.GetRequiredService<OrderService>().SyncAccountAsync(account, CancellationToken.None);

            var order = await db.EbayOrders.FirstAsync(o => o.EbayOrderId == "ord-payout-1");
            db.SettlementTransactions.Add(new Entities.SettlementTransaction
            {
                Id = Guid.NewGuid(),
                TeamId = teamId,
                EbayAccountId = accountId,
                ExternalTransactionId = "txn-payout-1",
                ExternalPayoutId = "PO-1",
                ExternalOrderId = "ord-payout-1",
                OrderId = order.Id,
                TransactionType = "SALE",
                // Ngữ nghĩa eBay Finances: Amount = số ĐÃ TRỪ phí (17.5), FeeAmount = phí (2.5) → người mua trả 20.
                Amount = 17.5m,
                FeeAmount = 2.5m,
                Currency = "USD",
                TransactionDate = DateTimeOffset.UtcNow,
                MatchStatus = Entities.TransactionMatchStatus.Matched
            });
            db.Payouts.Add(new Entities.Payout
            {
                Id = Guid.NewGuid(),
                TeamId = teamId,
                EbayAccountId = accountId,
                ExternalPayoutId = "PO-1",
                Amount = 17.5m,
                Currency = "USD",
                Status = "SUCCEEDED",
                PayoutDate = DateTimeOffset.UtcNow,
                TransactionCount = 1
            });
            await db.SaveChangesAsync();
        }

        var list = await client.GetFromJsonAsync<JsonElement>("/api/orders");
        var dto = list.EnumerateArray().First(o => o.GetProperty("ebayOrderId").GetString() == "ord-payout-1");
        var settlement = dto.GetProperty("settlement");
        Assert.Equal(JsonValueKind.Object, settlement.ValueKind);
        Assert.Equal(20m, settlement.GetProperty("saleAmount").GetDecimal());
        Assert.Equal(17.5m, settlement.GetProperty("payoutAmount").GetDecimal());
        Assert.Equal("SUCCEEDED", settlement.GetProperty("payoutStatus").GetString());

        // Đơn không có settlement → null, không hiện số 0 giả
        var other = list.EnumerateArray().FirstOrDefault(o => o.GetProperty("ebayOrderId").GetString() != "ord-payout-1");
        if (other.ValueKind == JsonValueKind.Object)
        {
            Assert.Equal(JsonValueKind.Null, other.GetProperty("settlement").ValueKind);
        }

        _factory.FakeSell.ClearOrdersAndFinance();
    }

    [Fact]
    public async Task Order_sync_stores_cancel_state_and_list_returns_it()
    {
        _factory.FakeSell.ClearOrdersAndFinance();
        var (client, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var canceled = Order("ord-cancel-1", "c1");
        canceled.CancelState = "CANCELED";
        _factory.FakeSell.AddOrders(canceled, Order("ord-cancel-2", "c2"));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var account = await db.EbayAccounts.FirstAsync(a => a.Id == accountId);
            await scope.ServiceProvider.GetRequiredService<OrderService>().SyncAccountAsync(account, CancellationToken.None);
        }

        var list = await client.GetFromJsonAsync<JsonElement>("/api/orders");
        var withCancel = list.EnumerateArray().First(o => o.GetProperty("ebayOrderId").GetString() == "ord-cancel-1");
        var without = list.EnumerateArray().First(o => o.GetProperty("ebayOrderId").GetString() == "ord-cancel-2");
        Assert.Equal("CANCELED", withCancel.GetProperty("cancelState").GetString());
        Assert.Equal(JsonValueKind.Null, without.GetProperty("cancelState").ValueKind);
        _factory.FakeSell.ClearOrdersAndFinance();
    }

    [Fact]
    public async Task Inbox_list_previews_last_message_and_system_email_skips_sla()
    {
        var (client, teamId, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var htmlBody = "<!DOCTYPE html><html><head><style>body{margin:0}</style></head><body><p>Your latest financial statement is ready</p></body></html>";
        Guid emailConvId;
        Guid chatConvId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var emailConv = new Entities.Conversation
            {
                Id = Guid.NewGuid(), TeamId = teamId, EbayAccountId = accountId,
                ExternalConversationId = "conv-sysmail", BuyerUsername = "Buyer",
                Unread = false, Kind = Entities.ConversationKind.Member,
                LastMessageAt = DateTimeOffset.UtcNow, LastInboundAt = DateTimeOffset.UtcNow,
            };
            emailConv.Messages.Add(new Entities.InboxMessage { Id = Guid.NewGuid(), ConversationId = emailConv.Id, ExternalMessageId = "m1", Direction = "Inbound", Body = htmlBody, SentAt = DateTimeOffset.UtcNow });
            var chatConv = new Entities.Conversation
            {
                Id = Guid.NewGuid(), TeamId = teamId, EbayAccountId = accountId,
                ExternalConversationId = "conv-realchat", BuyerUsername = "real_buyer",
                Unread = false, Kind = Entities.ConversationKind.Member,
                LastMessageAt = DateTimeOffset.UtcNow, LastInboundAt = DateTimeOffset.UtcNow,
            };
            chatConv.Messages.Add(new Entities.InboxMessage { Id = Guid.NewGuid(), ConversationId = chatConv.Id, ExternalMessageId = "m1", Direction = "Inbound", Body = "Is this in stock?", SentAt = DateTimeOffset.UtcNow });
            db.Conversations.AddRange(emailConv, chatConv);
            await db.SaveChangesAsync();
            emailConvId = emailConv.Id;
            chatConvId = chatConv.Id;
        }

        var list = await client.GetFromJsonAsync<JsonElement>("/api/inbox");
        var emailDto = list.EnumerateArray().First(c => c.GetProperty("id").GetGuid() == emailConvId);
        var chatDto = list.EnumerateArray().First(c => c.GetProperty("id").GetGuid() == chatConvId);

        // Email hệ thống: preview sạch HTML, KHÔNG chờ trả lời/SLA
        Assert.Contains("financial statement", emailDto.GetProperty("lastMessagePreview").GetString());
        Assert.DoesNotContain("<", emailDto.GetProperty("lastMessagePreview").GetString());
        Assert.False(emailDto.GetProperty("awaitingReply").GetBoolean());
        Assert.Equal(JsonValueKind.Null, emailDto.GetProperty("replyDueAt").ValueKind);
        // Chat khách thật: vẫn chờ trả lời + có preview
        Assert.True(chatDto.GetProperty("awaitingReply").GetBoolean());
        Assert.Equal("Is this in stock?", chatDto.GetProperty("lastMessagePreview").GetString());

        // Chi tiết: message đánh dấu isSystemEmail
        var detail = await client.GetFromJsonAsync<JsonElement>($"/api/inbox/{emailConvId}");
        var message = detail.GetProperty("messages").EnumerateArray().Single();
        Assert.True(message.GetProperty("isSystemEmail").GetBoolean());
        Assert.DoesNotContain("<", message.GetProperty("body").GetString());
    }

    [Fact]
    public async Task Mark_all_read_marks_member_conversations_only()
    {
        var (client, teamId, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Entities.Conversation Conv(string buyer, Entities.ConversationKind kind) => new()
            {
                Id = Guid.NewGuid(),
                TeamId = teamId,
                EbayAccountId = accountId,
                ExternalConversationId = $"conv-mar-{buyer}",
                BuyerUsername = buyer,
                Unread = true,
                Kind = kind,
                LastMessageAt = DateTimeOffset.UtcNow
            };
            db.Conversations.AddRange(Conv("mar-a", Entities.ConversationKind.Member), Conv("mar-b", Entities.ConversationKind.Member), Conv("mar-sys", Entities.ConversationKind.Ebay));
            await db.SaveChangesAsync();
        }

        var response = await client.PostAsJsonAsync("/api/inbox/mark-all-read", new { });
        response.EnsureSuccessStatusCode();
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(payload.GetProperty("marked").GetInt32() >= 2);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(0, await db.Conversations.CountAsync(c => c.EbayAccountId == accountId && c.Kind == Entities.ConversationKind.Member && c.Unread));
            // Thư hệ thống eBay KHÔNG bị đánh dấu — mặc định chỉ tab Khách
            Assert.Equal(1, await db.Conversations.CountAsync(c => c.EbayAccountId == accountId && c.Kind == Entities.ConversationKind.Ebay && c.Unread));
        }

        // Đánh dấu tab Từ eBay khi truyền kind
        var ebayResponse = await client.PostAsJsonAsync("/api/inbox/mark-all-read", new { kind = "Ebay", ebayAccountId = accountId });
        ebayResponse.EnsureSuccessStatusCode();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(0, await db.Conversations.CountAsync(c => c.EbayAccountId == accountId && c.Unread));
        }
    }

    [Fact]
    public async Task Inbox_sync_now_scopes_by_account_and_blocks_accountant()
    {
        var (client, teamId, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);

        // UI-12: nút "Đồng bộ" — truyền ebayAccountId thì chỉ kéo đúng store đó
        var response = await client.PostAsJsonAsync("/api/inbox/sync", new { ebayAccountId = accountId });
        response.EnsureSuccessStatusCode();
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1, payload.GetProperty("synced").GetInt32());

        // Kế toán không được vận hành chat → 403
        const string password = "AccountantPassword123";
        var email = $"acct-sync-{Guid.NewGuid():N}@example.com";
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<Entities.User>>();
            var accountant = new Entities.User
            {
                Id = Guid.NewGuid(),
                TeamId = teamId,
                Email = email,
                DisplayName = "Kế toán",
                Role = Entities.UserRole.Accountant,
                IsActive = true
            };
            accountant.PasswordHash = hasher.HashPassword(accountant, password);
            db.Users.Add(accountant);
            await db.SaveChangesAsync();
        }

        var accountantClient = _factory.CreateClient();
        var login = await accountantClient.PostAsJsonAsync("/api/auth/login", new { email, password });
        login.EnsureSuccessStatusCode();
        var loginBody = await login.Content.ReadFromJsonAsync<JsonElement>();
        accountantClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", loginBody.GetProperty("accessToken").GetString());
        var forbidden = await accountantClient.PostAsJsonAsync("/api/inbox/sync", new { });
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    private static RemoteOrder Order(string id, string buyer) => new()
    {
        OrderId = id,
        BuyerUsername = buyer,
        Total = 20,
        Currency = "USD",
        PaymentStatus = "PAID",
        FulfillmentStatus = "NOT_STARTED",
        CreationDate = DateTimeOffset.UtcNow.AddHours(-1),
        LastModified = DateTimeOffset.UtcNow.AddMinutes(-10),
        Lines =
        [
            new RemoteOrderLine { LineItemId = $"{id}-line", Title = "Widget", Quantity = 1, Price = 20, Sku = "SKU1" }
        ]
    };
}

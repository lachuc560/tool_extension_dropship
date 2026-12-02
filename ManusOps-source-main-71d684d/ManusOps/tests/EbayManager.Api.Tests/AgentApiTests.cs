using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Trending;
using EbayManager.Api.Features.Trending.Research;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

/// <summary>Trending phần 2: API cho AI agent — loại khóa, đề xuất + duyệt (AI chỉ đề xuất), hàng việc Terapeak / tìm ASIN có giữ chỗ.</summary>
public class AgentApiTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public AgentApiTests(CustomWebAppFactory factory) => _factory = factory;

    private DateTimeOffset Now => _factory.Clock.Now;

    [Fact]
    public async Task Guide_is_public_and_key_kinds_are_kept_apart()
    {
        var (admin, teamId) = await AdminAsync();
        var guide = await _factory.CreateClient().GetAsync("/api/agent/guide");
        guide.EnsureSuccessStatusCode();
        var text = await guide.Content.ReadAsStringAsync();
        Assert.Contains("/api/agent", text);
        Assert.Contains("UnifiedSearch", text);
        Assert.Contains("chỉ **đề xuất**", text);

        var employee = await UserClientAsync(admin, teamId, "Employee");
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.Client.PostAsJsonAsync("/api/trending/agents", new { name = "Muse" })).StatusCode);
        var agentKey = await CreateAgentKeyAsync(admin, "Muse Guide");
        var extensionKey = await CreateExtensionKeyAsync(admin, teamId);
        var agent = KeyClient(agentKey);
        var extension = KeyClient(extensionKey);

        var me = await agent.GetFromJsonAsync<JsonElement>("/api/agent/me", TestAuth.Json);
        Assert.Equal(("Muse Guide", "Agent"), (me.GetProperty("name").GetString(), me.GetProperty("kind").GetString()));
        // Khóa agent không dùng được đường của extension (nhập sản phẩm) và ngược lại.
        Assert.Equal(HttpStatusCode.Forbidden, (await agent.GetAsync("/api/extension/ping")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await extension.PostAsJsonAsync("/api/agent/keywords", new { keywords = new[] { new { keyword = "x y" } } })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await extension.PostAsJsonAsync("/api/agent/tasks/claim", new { types = new[] { "terapeak" } })).StatusCode);
        // Khóa extension không ghi loại việc → mặc định chỉ terapeak, không bị 403.
        Assert.Equal(HttpStatusCode.OK, (await extension.PostAsJsonAsync("/api/agent/tasks/claim", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await agent.GetAsync("/api/agent/keywords?since=2026-10-01T00:00:00%2B07:00")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await extension.PostAsJsonAsync("/api/agent/tasks/claim", new { types = new[] { "amazon_match" } })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await KeyClient("emk_live_" + new string('0', 48)).GetAsync("/api/agent/me")).StatusCode);

        var extensionKeys = await admin.GetFromJsonAsync<JsonElement>("/api/api-keys", TestAuth.Json);
        Assert.DoesNotContain(extensionKeys.EnumerateArray(), k => k.GetProperty("name").GetString() == "Muse Guide");
        var overview = await admin.GetFromJsonAsync<JsonElement>("/api/trending/agents", TestAuth.Json);
        var muse = overview.GetProperty("keys").EnumerateArray().Single(k => k.GetProperty("name").GetString() == "Muse Guide");
        (await admin.PostAsync($"/api/trending/agents/{muse.GetProperty("id").GetGuid()}/revoke", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await agent.GetAsync("/api/agent/me")).StatusCode);
    }

    [Fact]
    public async Task Work_tasks_are_read_only_for_agent_keys_and_scoped_to_the_keys_team()
    {
        var (admin, teamId) = await AdminAsync();
        var created = await admin.PostAsJsonAsync("/api/trending/agents", new { name = "Manuswork", kind = "WorkReader" });
        created.EnsureSuccessStatusCode();
        var reader = KeyClient((await created.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json)).GetProperty("apiKey").GetString()!);
        var agent = KeyClient(await CreateAgentKeyAsync(admin, "Muse đọc việc"));
        var extension = KeyClient(await CreateExtensionKeyAsync(admin, teamId));
        var otherTeam = Guid.NewGuid();
        var marker = Guid.NewGuid().ToString("N")[..8];
        await SeedAsync(db =>
        {
            db.Teams.Add(new Team { Id = otherTeam, Name = "Team khác " + marker });
            db.WorkTasks.Add(new WorkTask { Id = Guid.NewGuid(), TeamId = teamId, Title = "Mở " + marker, Department = WorkTaskDepartment.Fulfillment, Type = WorkTaskType.OrderIssue, LinkedEntityReference = "20-15208-25610", Deadline = Now.AddDays(1) });
            db.WorkTasks.Add(new WorkTask { Id = Guid.NewGuid(), TeamId = teamId, Title = "Xong lâu " + marker, Status = WorkTaskStatus.Done, UpdatedAt = Now.AddDays(-3), CompletedAt = Now.AddDays(-3) });
            db.WorkTasks.Add(new WorkTask { Id = Guid.NewGuid(), TeamId = teamId, Title = "Vừa xong " + marker, Status = WorkTaskStatus.Done, UpdatedAt = Now.AddHours(-2), CompletedAt = Now.AddHours(-2) });
            db.WorkTasks.Add(new WorkTask { Id = Guid.NewGuid(), TeamId = otherTeam, Title = "Team khác " + marker });
        });

        var rows = (await reader.GetFromJsonAsync<JsonElement>("/api/agent/work-tasks", TestAuth.Json)).EnumerateArray()
            .Where(r => r.GetProperty("title").GetString()!.EndsWith(marker)).ToList();
        Assert.Equal(new[] { "Mở " + marker, "Vừa xong " + marker }, rows.Select(r => r.GetProperty("title").GetString()).OrderBy(t => t).ToArray());
        var open = rows.Single(r => r.GetProperty("title").GetString() == "Mở " + marker);
        Assert.Equal(("Fulfillment", "OrderIssue", "Open", "20-15208-25610"), (open.GetProperty("department").GetString(), open.GetProperty("type").GetString(), open.GetProperty("status").GetString(), open.GetProperty("reference").GetString()));
        Assert.Equal(HttpStatusCode.Forbidden, (await extension.GetAsync("/api/agent/work-tasks")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateClient().GetAsync("/api/agent/work-tasks")).StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await reader.PostAsJsonAsync("/api/agent/work-tasks", new { })).StatusCode);
        // Khóa agent không đọc được email nhân viên; khóa chỉ đọc không gọi được bất kỳ đường nào khác của agent.
        Assert.Equal(HttpStatusCode.Forbidden, (await agent.GetAsync("/api/agent/work-tasks")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync("/api/agent/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsJsonAsync("/api/agent/keywords", new { keywords = new[] { new { keyword = "x y" } } })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsJsonAsync("/api/agent/tasks/claim", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync("/api/extension/ping")).StatusCode);
        var listed = (await admin.GetFromJsonAsync<JsonElement>("/api/trending/agents", TestAuth.Json)).GetProperty("keys").EnumerateArray().Single(k => k.GetProperty("name").GetString() == "Manuswork");
        Assert.Equal("WorkReader", listed.GetProperty("kind").GetString());
        (await admin.PostAsync($"/api/trending/agents/{listed.GetProperty("id").GetGuid()}/revoke", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await reader.GetAsync("/api/agent/work-tasks")).StatusCode);
    }

    [Fact]
    public async Task Agent_proposals_wait_for_a_reviewer_and_never_overwrite_human_status()
    {
        var (admin, teamId) = await AdminAsync();
        await ResetAsync();
        var agent = KeyClient(await CreateAgentKeyAsync(admin, "Grokbot"));
        var existingId = Guid.NewGuid();
        await SeedAsync(db => db.TrendingItems.Add(new TrendingItem
        {
            Id = existingId, Supplier = TrendingSupplier.Unknown, EbayItemId = "510000000002", EbayUrl = "https://www.ebay.com/itm/510000000002",
            EbayPrice = 30m, Sales = 60, Status = TrendingStatus.Shortlisted, Origin = TrendingOrigin.ZikKeyword, FirstSeenAt = Now, LastSeenAt = Now
        }));

        var keywords = await agent.PostAsJsonAsync("/api/agent/keywords", new { keywords = new[] { new { keyword = "Fidget Toys Party Favors", niche = "Toys", reason = "Movers & Shakers #2" }, new { keyword = "1", niche = (string?)null, reason = (string?)null } } });
        keywords.EnsureSuccessStatusCode();
        var keywordResult = await keywords.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal((1, 1), (keywordResult.GetProperty("added").GetInt32(), keywordResult.GetProperty("invalid").GetInt32()));

        var products = await agent.PostAsJsonAsync("/api/agent/products", new
        {
            products = new object[]
            {
                new { ebayItemId = "510000000001", ebayTitle = "Fidget toy pack", ebayPrice = 19.99m, ebaySold = 120, ebaySoldWindowDays = 30, supplier = "amazon", asin = "b0fidget01", supplierPrice = 8.5m, keyword = "fidget toys party favors", reason = "Bán 120/30 ngày, Amazon $8.50 Prime", evidence = new { terapeakSold90d = 5400 } },
                new { ebayItemId = "510000000003", supplier = "amazon", supplierUrl = "https://www.walmart.com/ip/Thing/123456789", reason = "URL không khớp nhà cung cấp amazon" },
                new { ebayItemId = "510000000002", supplier = "amazon", asin = "B0EXIST001", supplierPrice = 12m, reason = "Đã có trên eBay, tìm được nguồn Amazon" }
            }
        });
        products.EnsureSuccessStatusCode();
        var result = await products.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal((1, 1, 1), (result.GetProperty("created").GetInt32(), result.GetProperty("merged").GetInt32(), result.GetProperty("invalid").GetInt32()));
        Assert.Equal(1, result.GetProperty("errors")[0].GetProperty("index").GetInt32());

        Guid proposedId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var proposed = await db.TrendingItems.SingleAsync(i => i.EbayItemId == "510000000001");
            proposedId = proposed.Id;
            Assert.Equal((TrendingStatus.Proposed, TrendingOrigin.Agent, "Grokbot", "B0FIDGET01"), (proposed.Status, proposed.Origin, proposed.ProposedByAgent!, proposed.SupplierItemId!));
            Assert.Equal(8.54m, proposed.Profit); // 19,99 × 0,8675 − 0,30 − 8,50
            Assert.Contains("5400", proposed.EvidenceJson);
            Assert.NotNull(proposed.ResearchKeywordId);
            var merged = await db.TrendingItems.SingleAsync(i => i.Id == existingId);
            Assert.Equal((TrendingStatus.Shortlisted, TrendingSupplier.AmazonUS, "B0EXIST001", "Grokbot"), (merged.Status, merged.Supplier, merged.SupplierItemId!, merged.SupplierFoundBy!));
            Assert.Equal(ResearchKeywordSource.Agent, (await db.ResearchKeywords.SingleAsync(k => k.Keyword == "fidget toys party favors")).Source);
        }

        var employee = await UserClientAsync(admin, teamId, "Employee");
        var reviewer = await UserClientAsync(admin, teamId, "Employee", canReview: true);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.Client.PatchAsJsonAsync($"/api/trending/{proposedId}", new { status = "Shortlisted" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.Client.PostAsJsonAsync("/api/trending/review", new { ids = new[] { proposedId }, approve = true })).StatusCode);
        var bulk = await employee.Client.PostAsJsonAsync("/api/trending/status", new { ids = new[] { proposedId }, status = "Shortlisted" });
        Assert.Equal(HttpStatusCode.Forbidden, bulk.StatusCode);
        var list = await admin.GetFromJsonAsync<JsonElement>("/api/trending?status=Proposed", TestAuth.Json);
        Assert.Equal(1, list.GetProperty("counts").GetProperty("proposed").GetInt32());

        Assert.Equal(HttpStatusCode.Forbidden, (await reviewer.Client.GetAsync("/api/trending")).StatusCode);
        var reviewerId = (await admin.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("id").GetGuid();
        var review = await admin.PostAsJsonAsync("/api/trending/review", new { ids = new[] { proposedId, existingId }, approve = true });
        review.EnsureSuccessStatusCode();
        var reviewed = await review.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal((1, 1), (reviewed.GetProperty("updated").GetInt32(), reviewed.GetProperty("skipped").GetInt32()));
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var approved = await db.TrendingItems.SingleAsync(i => i.Id == proposedId);
            Assert.Equal(TrendingStatus.New, approved.Status);
            Assert.Equal(reviewerId, approved.ReviewedByUserId);
            Assert.True(await db.AuditLogs.AnyAsync(a => a.Action == "agent.products"));
        }

        // Bật "keyword của agent cũng phải duyệt" → keyword mới chờ duyệt, không quét.
        await SeedAsync(db => db.ZikConnections.Single().AgentKeywordsNeedReview = true);
        (await agent.PostAsJsonAsync("/api/agent/keywords", new { keywords = new[] { new { keyword = "sensory putty kids" } } })).EnsureSuccessStatusCode();
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(ResearchStatus.Proposed, (await db.ResearchKeywords.SingleAsync(k => k.Keyword == "sensory putty kids")).Status);
        }
    }

    [Fact]
    public async Task Tasks_are_leased_completed_failed_and_released_after_expiry()
    {
        var (admin, teamId) = await AdminAsync();
        await ResetAsync();
        var agent = KeyClient(await CreateAgentKeyAsync(admin, "Muse"));
        var keywordId = Guid.NewGuid();
        var itemId = Guid.NewGuid();
        await SeedAsync(db =>
        {
            db.ResearchKeywords.Add(new ResearchKeyword { Id = keywordId, Keyword = "packing cubes", Source = ResearchKeywordSource.Manual, NextRunAt = Now.AddDays(1), LastRunAt = Now, ZikSales = 900, ZikListingsReturned = 60, ZikListingsWithSales = 40, ZikTotalListings = 40000, ZikAveragePrice = 22m });
            db.TrendingItems.Add(new TrendingItem
            {
                Id = itemId, Supplier = TrendingSupplier.Unknown, EbayItemId = "520000000001", EbayUrl = "https://www.ebay.com/itm/520000000001", EbayTitle = "Packing Cubes 6 Set",
                EbayPrice = 24.99m, Sales = 80, Upc = "849082003338", ResearchKeywordId = keywordId, OriginKeyword = "packing cubes",
                Status = TrendingStatus.New, Origin = TrendingOrigin.ZikKeyword, FirstSeenAt = Now, LastSeenAt = Now
            });
        });
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var tasks = scope.ServiceProvider.GetRequiredService<AgentTaskService>();
            await tasks.EnsureTerapeakTaskAsync(await db.ResearchKeywords.SingleAsync(k => k.Id == keywordId), 5, null, CancellationToken.None);
            await db.SaveChangesAsync();
        }

        var employee = await UserClientAsync(admin, teamId, "Employee");
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.Client.PostAsync($"/api/trending/{itemId}/find-supplier", null)).StatusCode);
        var find = await admin.PostAsync($"/api/trending/{itemId}/find-supplier", null);
        Assert.Equal(HttpStatusCode.Accepted, find.StatusCode);
        Assert.True((await find.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("queued").GetBoolean());
        Assert.False((await (await admin.PostAsync($"/api/trending/{itemId}/find-supplier", null)).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("queued").GetBoolean());

        var claimed = await (await agent.PostAsJsonAsync("/api/agent/tasks/claim", new { types = new[] { "terapeak" }, limit = 5 })).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1, claimed.GetArrayLength());
        var terapeak = claimed[0];
        Assert.Equal("packing cubes", terapeak.GetProperty("payload").GetProperty("keyword").GetString());
        var terapeakId = terapeak.GetProperty("id").GetGuid();
        var done = await agent.PostAsJsonAsync($"/api/agent/tasks/{terapeakId}/complete", new
        {
            terapeak = new
            {
                sold = 27613, soldListings = 6133, unsoldListings = 41134, sellers = 4441, averagePrice = 24.85m, priceChangePercent = -17.52m, revenue = 686069.84m, activeListings = 1000,
                // Bảng listing bán chạy 90 ngày: chỉ lưu listing bán ≥ min và giá trong khoảng cài đặt.
                listings = new object[]
                {
                    new { itemId = "760000000001", title = "Packing Cubes 6 Set Travel Organizer", imageUrl = "https://i.ebayimg.com/p.jpg", sold = 412, price = 19.99m },
                    new { itemId = "760000000002", title = "Packing cube single", sold = 3, price = 12m },
                    new { itemId = "760000000003", title = "Luxury trunk", sold = 50, price = 900m },
                    new { itemId = "not-an-id", title = "x", sold = 99, price = 20m }
                }
            }
        });
        done.EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await agent.PostAsJsonAsync($"/api/agent/tasks/{terapeakId}/complete", new { terapeak = new { sold = 1 } })).StatusCode);

        var amazonTask = (await (await agent.PostAsJsonAsync("/api/agent/tasks/claim", new { types = new[] { "amazon_match" } })).Content.ReadFromJsonAsync<JsonElement>())[0];
        Assert.Equal("849082003338", amazonTask.GetProperty("payload").GetProperty("upc").GetString());
        (await agent.PostAsJsonAsync($"/api/agent/tasks/{amazonTask.GetProperty("id").GetGuid()}/complete", new
        {
            amazon = new { asin = "B0CUBES001", title = "Packing Cubes 6 pcs", price = 13.99m, imageUrl = "https://m.media-amazon.com/c.jpg", rating = 4.6m, reviews = 12000, prime = true }
        })).EnsureSuccessStatusCode();

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var keyword = await db.ResearchKeywords.SingleAsync(k => k.Id == keywordId);
            Assert.Equal((27613, 4441), (keyword.TerapeakSold!.Value, keyword.TerapeakSellers!.Value));
            Assert.Equal(12.98m, keyword.TerapeakSellThroughPercent); // 6133 / (6133 + 41134) = 12,975…
            Assert.NotNull(keyword.Score);
            Assert.True(await db.ResearchRuns.AnyAsync(r => r.KeywordId == keywordId && r.Source == ResearchRunSource.Terapeak && r.ReportedBy == "Muse"));
            var fromTerapeak = await db.TrendingItems.SingleAsync(i => i.Origin == TrendingOrigin.Terapeak);
            Assert.Equal(("760000000001", 412, 90, keywordId, "packing cubes"), (fromTerapeak.EbayItemId, fromTerapeak.Sales!.Value, fromTerapeak.SalesWindowDays!.Value, fromTerapeak.ResearchKeywordId!.Value, fromTerapeak.OriginKeyword));
            var item = await db.TrendingItems.SingleAsync(i => i.Id == itemId);
            Assert.Equal((TrendingSupplier.AmazonUS, "B0CUBES001", "https://www.amazon.com/dp/B0CUBES001", "Muse"), (item.Supplier, item.SupplierItemId!, item.SupplierUrl!, item.SupplierFoundBy!));
            Assert.Equal((13.99m, 12000), (item.SupplierPrice!.Value, item.SupplierReviews!.Value));
            Assert.NotNull(item.Profit);
            Assert.Equal(TrendingStatus.New, item.Status);

            // Việc mới để thử báo lỗi + hết hạn giữ chỗ.
            var tasks = scope.ServiceProvider.GetRequiredService<AgentTaskService>();
            await tasks.EnsureTerapeakTaskAsync(keyword, 1, null, CancellationToken.None);
            await db.SaveChangesAsync();
        }

        var retry = (await (await agent.PostAsJsonAsync("/api/agent/tasks/claim", new { types = new[] { "terapeak" } })).Content.ReadFromJsonAsync<JsonElement>())[0];
        var retryId = retry.GetProperty("id").GetGuid();
        // Bị eBay chặn / đăng xuất: trả việc về hàng mà không tính lần thử.
        (await agent.PostAsync($"/api/agent/tasks/{retryId}/release", null)).EnsureSuccessStatusCode();
        await AssertTaskAsync(retryId, AgentTaskStatus.Queued, 0);
        Assert.Equal(HttpStatusCode.Conflict, (await agent.PostAsync($"/api/agent/tasks/{retryId}/release", null)).StatusCode);
        retry = (await (await agent.PostAsJsonAsync("/api/agent/tasks/claim", new { types = new[] { "terapeak" } })).Content.ReadFromJsonAsync<JsonElement>())[0];
        Assert.Equal(retryId, retry.GetProperty("id").GetGuid());
        (await agent.PostAsJsonAsync($"/api/agent/tasks/{retryId}/fail", new { error = "eBay yêu cầu đăng nhập lại", retryable = true })).EnsureSuccessStatusCode();
        await AssertTaskAsync(retryId, AgentTaskStatus.Queued, 1);

        // Nhận rồi im lặng quá 20 phút → quay lại hàng; đủ 3 lần thì dừng.
        for (var attempt = 2; attempt <= 3; attempt++)
        {
            var again = await (await agent.PostAsJsonAsync("/api/agent/tasks/claim", new { types = new[] { "terapeak" } })).Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(retryId, again[0].GetProperty("id").GetGuid());
            _factory.Clock.Now = _factory.Clock.Now.AddMinutes(21);
        }

        var none = await (await agent.PostAsJsonAsync("/api/agent/tasks/claim", new { types = new[] { "terapeak" } })).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(0, none.GetArrayLength());
        await AssertTaskAsync(retryId, AgentTaskStatus.Failed, 3);

        var overview = await admin.GetFromJsonAsync<JsonElement>("/api/trending/agents", TestAuth.Json);
        Assert.Contains(overview.GetProperty("recentTasks").EnumerateArray(), t => t.GetProperty("subject").GetString() == "packing cubes");
    }

    [Fact]
    public async Task Shortlisting_queues_an_import_only_for_the_shortlisters_extension_which_links_the_new_source_product()
    {
        await ResetAsync();
        var (admin, teamId) = await AdminAsync();
        var (operatorAdmin, operatorAdminId) = await UserClientAsync(admin, teamId, "SystemAdmin");
        var created = await operatorAdmin.PostAsJsonAsync("/api/api-keys", new { teamId, name = "Chrome quản trị" });
        created.EnsureSuccessStatusCode();
        var operatorAdminExtension = KeyClient((await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("apiKey").GetString()!);
        var adminExtension = KeyClient(await CreateExtensionKeyAsync(admin, teamId));
        var agent = KeyClient(await CreateAgentKeyAsync(admin, "Muse Import"));
        var itemId = Guid.NewGuid();
        var walmartId = Guid.NewGuid();
        await SeedAsync(db => db.TrendingItems.AddRange(
            new TrendingItem
            {
                Id = itemId, Supplier = TrendingSupplier.AmazonUS, SupplierItemId = "B0IMPORT01", SupplierUrl = "https://www.amazon.com/dp/B0IMPORT01",
                SupplierTitle = "Poly mailers 10x13", EbayItemId = "720000000001", EbayUrl = "https://www.ebay.com/itm/720000000001", EbayPrice = 21.99m,
                Origin = TrendingOrigin.ZikExplorer, LastSeenAt = Now
            },
            new TrendingItem
            {
                Id = walmartId, Supplier = TrendingSupplier.Unknown, EbayItemId = "720000000002", EbayUrl = "https://www.ebay.com/itm/720000000002",
                EbayPrice = 30m, Origin = TrendingOrigin.ZikKeyword, LastSeenAt = Now
            }));

        var chosen = await operatorAdmin.PatchAsJsonAsync($"/api/trending/{itemId}", new { status = "Shortlisted" });
        chosen.EnsureSuccessStatusCode();
        Assert.True((await chosen.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json)).GetProperty("importQueued").GetBoolean());
        // Chưa có nguồn thì chưa có gì để nhập.
        (await operatorAdmin.PatchAsJsonAsync($"/api/trending/{walmartId}", new { status = "Shortlisted" })).EnsureSuccessStatusCode();

        // Việc chỉ cho extension của người bấm Chọn; agent không nhận được việc import.
        Assert.Equal(HttpStatusCode.Forbidden, (await agent.PostAsJsonAsync("/api/agent/tasks/claim", new { types = new[] { "import" } })).StatusCode);
        var others = await adminExtension.PostAsJsonAsync("/api/agent/tasks/claim", new { types = new[] { "import" } });
        Assert.Empty((await others.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json)).EnumerateArray());
        var claim = await operatorAdminExtension.PostAsJsonAsync("/api/agent/tasks/claim", new { types = new[] { "terapeak", "import" }, limit = 5 });
        var task = Assert.Single((await claim.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json)).EnumerateArray());
        Assert.Equal("import", task.GetProperty("type").GetString());
        var payload = task.GetProperty("payload");
        Assert.Equal(("https://www.amazon.com/dp/B0IMPORT01", "Amazon"), (payload.GetProperty("url").GetString(), payload.GetProperty("supplier").GetString()));

        // Extension nhập bằng /api/source-products/import (sản phẩm nguồn của team) rồi báo xong → dòng sang "Đã nhập".
        var sourceId = Guid.NewGuid();
        await SeedAsync(db => db.SourceProducts.Add(new SourceProduct
        {
            Id = sourceId, TeamId = teamId, ImportedByUserId = operatorAdminId, Source = "Amazon", SourceProductId = "B0IMPORT0X",
            SourceUrl = "https://www.amazon.com/dp/B0IMPORT0X", Title = "Poly mailers 10x13 (variant)", Price = 12.79m, Fingerprint = Guid.NewGuid().ToString("N")
        }));
        var taskId = task.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await operatorAdminExtension.PostAsJsonAsync($"/api/agent/tasks/{taskId}/complete", new { import = new { sourceProductId = Guid.NewGuid() } })).StatusCode);
        // Đúng dạng extension gửi: sourceProductId + productId lấy từ phản hồi /api/source-products/import.
        (await operatorAdminExtension.PostAsJsonAsync($"/api/agent/tasks/{taskId}/complete", new { import = new { sourceProductId = sourceId, productId = Guid.NewGuid() } })).EnsureSuccessStatusCode();
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var item = await db.TrendingItems.SingleAsync(i => i.Id == itemId);
            Assert.Equal((TrendingStatus.Imported, sourceId, operatorAdminId), (item.Status, item.SourceProductId!.Value, item.StatusChangedByUserId!.Value));
            Assert.False(await db.AgentTasks.AnyAsync(t => t.TrendingItemId == walmartId && t.Type == AgentTaskType.Import));
        }

        // Nhập tay (popup) trước khi extension làm: linker gắn dòng và đóng việc → extension không nhập trùng.
        var manual = Guid.NewGuid();
        await SeedAsync(db => db.TrendingItems.Add(new TrendingItem
        {
            Id = manual, Supplier = TrendingSupplier.AmazonUS, SupplierItemId = "B0MANUAL01", SupplierUrl = "https://amazon.com/dp/B0MANUAL01",
            EbayItemId = "720000000004", EbayUrl = "https://www.ebay.com/itm/720000000004", EbayPrice = 30m, Origin = TrendingOrigin.ZikAutopilot, LastSeenAt = Now
        }));
        (await operatorAdmin.PatchAsJsonAsync($"/api/trending/{manual}", new { status = "Shortlisted" })).EnsureSuccessStatusCode();
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var queued = await db.AgentTasks.SingleAsync(t => t.TrendingItemId == manual);
            Assert.Contains("https://www.amazon.com/dp/B0MANUAL01", queued.PayloadJson); // dựng lại từ ASIN, không dùng link không www
            var handTyped = new SourceProduct
            {
                Id = Guid.NewGuid(), TeamId = teamId, ImportedByUserId = operatorAdminId, Source = "Amazon", SourceProductId = "B0MANUAL01",
                SourceUrl = "https://www.amazon.com/dp/B0MANUAL01", Title = "Manual", Price = 9m, Fingerprint = Guid.NewGuid().ToString("N")
            };
            db.SourceProducts.Add(handTyped);
            await db.SaveChangesAsync();
            await scope.ServiceProvider.GetRequiredService<TrendingImportLinker>().LinkAsync(handTyped, CancellationToken.None);
        }

        var none = await operatorAdminExtension.PostAsJsonAsync("/api/agent/tasks/claim", new { types = new[] { "import" } });
        Assert.Empty((await none.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json)).EnumerateArray());

        // Bỏ chọn trước khi extension nhận → việc bị hủy.
        var again = Guid.NewGuid();
        await SeedAsync(db => db.TrendingItems.Add(new TrendingItem
        {
            Id = again, Supplier = TrendingSupplier.AmazonUS, SupplierItemId = "B0AGAIN001", SupplierUrl = "https://www.amazon.com/dp/B0AGAIN001",
            EbayItemId = "720000000003", EbayUrl = "https://www.ebay.com/itm/720000000003", EbayPrice = 30m, Origin = TrendingOrigin.ZikExplorer, LastSeenAt = Now
        }));
        (await operatorAdmin.PostAsJsonAsync("/api/trending/status", new { ids = new[] { again }, status = "Shortlisted" })).EnsureSuccessStatusCode();
        (await operatorAdmin.PostAsJsonAsync("/api/trending/status", new { ids = new[] { again }, status = "Dismissed" })).EnsureSuccessStatusCode();
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var cancelled = await scope.ServiceProvider.GetRequiredService<AppDbContext>().AgentTasks.SingleAsync(t => t.TrendingItemId == again);
            Assert.Equal((AgentTaskStatus.Failed, "Đã bỏ chọn trước khi nhập."), (cancelled.Status, cancelled.Error));
        }
    }

    private async Task AssertTaskAsync(Guid id, AgentTaskStatus status, int attempts)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var task = await scope.ServiceProvider.GetRequiredService<AppDbContext>().AgentTasks.SingleAsync(t => t.Id == id);
        Assert.Equal((status, attempts), (task.Status, task.Attempts));
    }

    private HttpClient KeyClient(string key)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", key);
        return client;
    }

    private static async Task<string> CreateAgentKeyAsync(HttpClient admin, string name)
    {
        var response = await admin.PostAsJsonAsync("/api/trending/agents", new { name });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("apiKey").GetString()!;
    }

    private static async Task<string> CreateExtensionKeyAsync(HttpClient admin, Guid teamId)
    {
        var response = await admin.PostAsJsonAsync("/api/api-keys", new { teamId, name = "Chrome ở văn phòng" });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("apiKey").GetString()!;
    }

    private async Task SeedAsync(Action<AppDbContext> seed)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.GetZikConnectionAsync(CancellationToken.None);
        seed(db);
        await db.SaveChangesAsync();
    }

    private async Task ResetAsync()
    {
        _factory.FakeZik.Reset();
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.ResearchKeywords.RemoveRange(db.ResearchKeywords);
        db.ResearchRuns.RemoveRange(db.ResearchRuns);
        db.AgentTasks.RemoveRange(db.AgentTasks);
        db.TrendingItems.RemoveRange(db.TrendingItems);
        db.ZikConnections.RemoveRange(db.ZikConnections);
        await db.SaveChangesAsync();
    }

    private async Task<(HttpClient Client, Guid TeamId)> AdminAsync()
    {
        var client = _factory.CreateClient();
        var token = await TestAuth.LoginAsync(client, CustomWebAppFactory.AdminEmail, CustomWebAppFactory.AdminPassword);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var teams = await client.GetFromJsonAsync<JsonElement>("/api/teams");
        return (client, teams[0].GetProperty("id").GetGuid());
    }

    private async Task<(HttpClient Client, Guid UserId)> UserClientAsync(HttpClient admin, Guid teamId, string role, bool canReview = false)
    {
        var email = $"{role.ToLowerInvariant()}-{Guid.NewGuid():N}@test.local";
        const string password = "AgentRole123!";
        var created = await admin.PostAsJsonAsync("/api/users", new { email, password, displayName = role, role, teamId });
        created.EnsureSuccessStatusCode();
        var userId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        if (canReview) (await admin.PutAsJsonAsync($"/api/users/{userId}", new { canReviewAgentProposals = true })).EnsureSuccessStatusCode();
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await TestAuth.LoginAsync(client, email, password));
        return (client, userId);
    }
}

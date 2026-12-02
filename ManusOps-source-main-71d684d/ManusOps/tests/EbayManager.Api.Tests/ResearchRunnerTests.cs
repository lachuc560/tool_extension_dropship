using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Trending;
using EbayManager.Api.Features.Trending.Research;
using EbayManager.Api.Integrations.Zik;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

/// <summary>Trending phần 2: bộ máy quét liên tục keyword / seller bằng ZIK (nhịp, trần ngày, lỗi, điểm, lưu sản phẩm, tự mở rộng kho).</summary>
public class ResearchRunnerTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public ResearchRunnerTests(CustomWebAppFactory factory) => _factory = factory;

    private DateTimeOffset Now => _factory.Clock.Now;

    [Fact]
    public async Task Due_keywords_run_by_priority_and_save_runs_items_scores_tasks_and_expansion()
    {
        await ResetAsync();
        await SeedKeywordsAsync(
            Keyword("a hot thing", priority: 5),
            Keyword("cold thing"),
            Keyword("future thing", nextRunAt: Now.AddDays(1)));
        _factory.FakeZik.KeywordResults["a hot thing"] = FakeZikClient.Research(1500, 25m,
            ("110000000001", 400, 19.99m, "s1", "Cat Tree Tower Condo Large"),
            ("110000000002", 300, 24.99m, "s2", "Cat Tree Tower Condo Small"),
            ("110000000003", 150, 22m, "s3", "Cat Tree Tower Condo Wood"),
            ("110000000004", 5, 22m, "s4", "Low seller thing"),
            ("110000000005", 50, 400m, "s5", "Too pricey thing"));
        _factory.FakeZik.KeywordResults["cold thing"] = FakeZikClient.Research(250000, 3m, ("120000000001", 2, 3m, "c1", "Cold"));

        var result = await RunAsync(maxCalls: 2);

        // Keyword mở rộng vào hàng ngay (lượt sau quét), xếp sau keyword đến hạn sớm hơn.
        Assert.Equal(["a hot thing", "cold thing"], _factory.FakeZik.KeywordRequests);
        Assert.Equal((2, "max_calls"), (result.Keywords, result.StoppedBecause));
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hot = await db.ResearchKeywords.SingleAsync(k => k.Keyword == "a hot thing");
        Assert.Equal(905, hot.ZikSales);
        Assert.Equal(ResearchHeat.Hot, hot.Heat);
        Assert.True(hot.Score >= 70);
        Assert.Equal(Now.AddDays(2), hot.NextRunAt);
        Assert.Equal((1, 3), (hot.RunCount, hot.Priority)); // quét lại keyword nóng đi trước keyword mới của agent
        Assert.NotNull(hot.HotSince);
        var cold = await db.ResearchKeywords.SingleAsync(k => k.Keyword == "cold thing");
        Assert.Equal(ResearchHeat.Cold, cold.Heat);
        Assert.Equal(Now.AddDays(21), cold.NextRunAt);

        // Chỉ listing bán ≥10 và giá $10–150 được lưu, gắn keyword gốc, chưa rõ nhà cung cấp.
        var items = await db.TrendingItems.Where(i => i.ResearchKeywordId == hot.Id).OrderByDescending(i => i.Sales).ToListAsync();
        Assert.Equal(["110000000001", "110000000002", "110000000003"], items.Select(i => i.EbayItemId));
        Assert.All(items, i => Assert.Equal((TrendingOrigin.ZikKeyword, TrendingSupplier.Unknown, "a hot thing"), (i.Origin, i.Supplier, i.OriginKeyword)));
        Assert.All(items, i => Assert.NotNull(i.Score));

        Assert.Equal(2, await db.ResearchRuns.CountAsync(r => r.Source == ResearchRunSource.ZikKeyword));
        Assert.True(await db.AgentTasks.AnyAsync(t => t.Type == AgentTaskType.Terapeak && t.KeywordId == hot.Id && t.Status == AgentTaskStatus.Queued));
        Assert.False(await db.AgentTasks.AnyAsync(t => t.KeywordId == cold.Id));
        // Cụm từ lặp ≥3/20 tên listing bán chạy → keyword mới; seller bán ≥100 → theo dõi.
        Assert.True(await db.ResearchKeywords.AnyAsync(k => k.Keyword == "cat tree tower condo" && k.Source == ResearchKeywordSource.Expansion && k.SourceDetail == "a hot thing"));
        Assert.Equal(["s1", "s2", "s3"], await db.ResearchSellers.Where(s => s.Source == ResearchSellerSource.Keyword).OrderBy(s => s.SellerName).Select(s => s.SellerName).ToListAsync());
        var day = DateOnly.FromDateTime(Now.UtcDateTime);
        Assert.Equal(3, await db.ResearchRuns.Where(r => r.Day == day).SumAsync(r => r.ItemsCreated));
        Assert.Equal(1, (await db.ResearchDailyStats.SingleAsync(d => d.Day == day)).HotKeywords);
        Assert.Equal(2, (await db.ZikConnections.SingleAsync()).ResearchCallsToday);
    }

    [Fact]
    public async Task Daily_cap_stops_and_zik_errors_pause_research()
    {
        await ResetAsync(dailyCap: 1);
        await SeedKeywordsAsync(Keyword("first one", priority: 2), Keyword("second one"));

        var capped = await RunAsync();
        Assert.Equal((1, "daily_cap"), (capped.Keywords, capped.StoppedBecause));
        Assert.Equal(["first one"], _factory.FakeZik.KeywordRequests);

        await ResetAsync();
        await SeedKeywordsAsync(Keyword("odd keyword", priority: 3), Keyword("broken zik", priority: 2), Keyword("never reached"));
        _factory.FakeZik.KeywordFailures["odd keyword"] = new ZikException("bad_response", "ZIK báo lỗi");
        _factory.FakeZik.KeywordFailures["broken zik"] = new ZikException("http_error", "ZIK trả lỗi 502");

        var failed = await RunAsync();
        Assert.Equal("http_error", failed.StoppedBecause);
        Assert.Equal(["odd keyword", "broken zik"], _factory.FakeZik.KeywordRequests);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var connection = await db.ZikConnections.SingleAsync();
            Assert.Equal(Now.AddMinutes(30), connection.ResearchPausedUntil);
            Assert.Contains("502", connection.ResearchLastError);
            // Một keyword ZIK không đọc được → dời 7 ngày; lỗi kết nối → thử lại sau 1 giờ.
            Assert.Equal(Now.AddDays(7), (await db.ResearchKeywords.SingleAsync(k => k.Keyword == "odd keyword")).NextRunAt);
            Assert.Equal(Now.AddHours(1), (await db.ResearchKeywords.SingleAsync(k => k.Keyword == "broken zik")).NextRunAt);
        }

        _factory.FakeZik.KeywordRequests.Clear();
        Assert.Equal("paused", (await RunAsync()).StoppedBecause);
        Assert.Empty(_factory.FakeZik.KeywordRequests);
    }

    [Fact]
    public async Task Session_taken_mid_run_stops_without_blaming_the_keyword_and_yield_skips_later_ticks()
    {
        await ResetAsync();
        await SeedKeywordsAsync(Keyword("first one", priority: 2), Keyword("kicked here"));
        _factory.FakeZik.KeywordFailures["kicked here"] = new ZikException("session_taken", "Tài khoản ZIK vừa đăng nhập ở nơi khác");
        // ZikClient thật ghi mốc nhường qua store vào cùng dòng ZikConnection; giả lập bằng cách ghi trước khi ném lỗi.
        _factory.FakeZik.BeforeKeyword = keyword =>
        {
            if (keyword != "kicked here") return;
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.ZikConnections.Single().SessionYieldUntil = Now.AddHours(3);
            db.SaveChanges();
        };

        var result = await RunAsync();

        Assert.Equal((1, "yielded"), (result.Keywords, result.StoppedBecause));
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var kicked = await db.ResearchKeywords.SingleAsync(k => k.Keyword == "kicked here");
            Assert.Null(kicked.LastError); // không phải lỗi của keyword: giữ nguyên hạn để quét ngay khi lấy lại phiên
            Assert.True(kicked.NextRunAt <= Now);
            var connection = await db.ZikConnections.SingleAsync();
            Assert.Null(connection.ResearchPausedUntil);
            Assert.Null(connection.ResearchLastError);
        }

        _factory.FakeZik.KeywordRequests.Clear();
        Assert.Equal("yielded", (await RunAsync()).StoppedBecause);
        Assert.Empty(_factory.FakeZik.KeywordRequests);
    }

    [Fact]
    public async Task Seller_run_keeps_30_day_best_sellers_and_marks_amazon_dropship_supplier()
    {
        await ResetAsync();
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.ResearchSellers.Add(new ResearchSeller { Id = Guid.NewGuid(), SellerName = "shopx", NextRunAt = Now.AddMinutes(-1) });
            await db.SaveChangesAsync();
        }

        _factory.FakeZik.SellerResults["shopx"] = new ZikSellerResearch("shopx", 200, 80m, 900, 20000m, 22m, 5000, "US", true, false, false,
        [
            new ZikSellerListing("210000000001", "Cat Tree Tower Condo", 29.99m, 20, 40, 90, 300, "https://i.ebayimg.com/a.jpg", null),
            new ZikSellerListing("210000000002", "Slow item", 29.99m, 0, 1, 3, 10, null, null)
        ]);

        var result = await RunAsync();

        Assert.Equal(1, result.Sellers);
        await using var check = _factory.Services.CreateAsyncScope();
        var data = check.ServiceProvider.GetRequiredService<AppDbContext>();
        var item = await data.TrendingItems.SingleAsync(i => i.EbayItemId.StartsWith("2100000000"));
        Assert.Equal((TrendingOrigin.ZikSeller, TrendingSupplier.AmazonUS, 90, 20, 30), (item.Origin, item.Supplier, item.Sales!.Value, item.Sales7d!.Value, item.SalesWindowDays!.Value));
        Assert.Equal("shopx", item.EbaySeller);
        var seller = await data.ResearchSellers.SingleAsync();
        Assert.NotNull(seller.Score);
        Assert.True(seller.IsAmazonDropship);
        Assert.True(seller.NextRunAt > Now);
        Assert.True(await data.ResearchRuns.AnyAsync(r => r.SellerId == seller.Id && r.Source == ResearchRunSource.ZikSeller && r.Sales == 900));
    }

    [Fact]
    public async Task Keyword_listing_merges_into_existing_autopilot_row_without_overwriting_its_numbers()
    {
        await ResetAsync();
        var existingId = Guid.NewGuid();
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.TrendingItems.Add(new TrendingItem
            {
                Id = existingId, Supplier = TrendingSupplier.AmazonUS, SupplierItemId = "B0AUTO0001", EbayItemId = "310000000001",
                EbayUrl = "https://www.ebay.com/itm/310000000001", Sales = 42, SalesWindowDays = 30, Origin = TrendingOrigin.ZikAutopilot,
                Status = TrendingStatus.Shortlisted, FirstSeenAt = Now.AddDays(-3), LastSeenAt = Now.AddDays(-3)
            });
            await db.SaveChangesAsync();
        }

        await SeedKeywordsAsync(Keyword("merge test"));
        _factory.FakeZik.KeywordResults["merge test"] = FakeZikClient.Research(5000, 30m, ("310000000001", 400, 29.99m, "x", "Merge test listing"));

        await RunAsync();

        await using var check = _factory.Services.CreateAsyncScope();
        var data = check.ServiceProvider.GetRequiredService<AppDbContext>();
        var row = await data.TrendingItems.SingleAsync(i => i.EbayItemId == "310000000001");
        Assert.Equal(existingId, row.Id);
        Assert.Equal((TrendingOrigin.ZikAutopilot, 42, TrendingStatus.Shortlisted, 2), (row.Origin, row.Sales!.Value, row.Status, row.TimesSeen));
        Assert.Equal("merge test", row.OriginKeyword);
        Assert.Equal(Now, row.LastSeenAt);
    }

    [Fact]
    public async Task Zik_sources_fill_the_pool_and_nightly_harvests_catalog_titles()
    {
        await ResetAsync();
        var today = DateOnly.FromDateTime(Now.UtcDateTime);
        await SeedKeywordsAsync(Keyword("java coffee beans", nextRunAt: Now.AddDays(10), lastRunAt: Now.AddDays(-3)));
        _factory.FakeZik.Niches.Add(new ZikNiche("Java Coffee Beans", 81942, true));
        _factory.FakeZik.Niches.Add(new ZikNiche("white poly mailers", 48814, false));
        _factory.FakeZik.Events.Add(new ZikUpcomingEvent("Halloween", today.AddDays(20), ["Halloween costume", "pumpkin lights"]));
        _factory.FakeZik.Events.Add(new ZikUpcomingEvent("Valentine's Day", today.AddDays(120), ["rose teddy bear"]));
        _factory.FakeZik.Weekly.Add(new ZikWeeklyBestSeller("225091559627", "Pokemon 30th Anniversary Booster Bundle New Sealed", 607, 79.88m, "p", null));
        _factory.FakeZik.HotSellers.Add(new ZikTrendingSeller("Gruv-Entertainment", 745998, 671336, true, "US"));

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var sources = scope.ServiceProvider.GetRequiredService<ResearchSources>();
            var result = await sources.RefreshFromZikAsync(CancellationToken.None);
            Assert.Equal((1, 2, 1, 1, 1), (result.Niches, result.EventKeywords, result.BestSellers, result.Sellers, result.Bumped));
        }

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var bumped = await db.ResearchKeywords.SingleAsync(k => k.Keyword == "java coffee beans");
            Assert.Equal(Now, bumped.NextRunAt);
            Assert.Equal(6, bumped.Priority);
            var halloween = await db.ResearchKeywords.SingleAsync(k => k.Keyword == "pumpkin lights");
            Assert.Equal((ResearchKeywordSource.ZikEvent, 7), (halloween.Source, halloween.Priority));
            Assert.Equal($"Halloween ({today.AddDays(20):dd/MM})", halloween.SourceDetail);
            Assert.False(await db.ResearchKeywords.AnyAsync(k => k.Keyword == "rose teddy bear")); // quá 60 ngày
            Assert.True(await db.ResearchKeywords.AnyAsync(k => k.Source == ResearchKeywordSource.ZikBestSeller && k.Keyword == "pokemon 30th anniversary booster"));
            Assert.True(await db.ResearchSellers.AnyAsync(s => s.SellerName == "gruv-entertainment" && s.Source == ResearchSellerSource.ZikTrending));

            var teamId = await db.Teams.Select(t => t.Id).FirstAsync();
            db.Products.AddRange(
                new Product { Id = Guid.NewGuid(), TeamId = teamId, Sku = $"S-{Guid.NewGuid():N}"[..12], Title = "Bamboo Shoe Organizer Rack 4 Tier" },
                new Product { Id = Guid.NewGuid(), TeamId = teamId, Sku = $"S-{Guid.NewGuid():N}"[..12], Title = "Bamboo Shoe Organizer Rack Small" },
                new Product { Id = Guid.NewGuid(), TeamId = teamId, Sku = $"S-{Guid.NewGuid():N}"[..12], Title = "Poster One Off", Channel = CatalogChannel.Pod });
            await db.SaveChangesAsync();
        }

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var nightly = await scope.ServiceProvider.GetRequiredService<ResearchSources>().NightlyAsync(CancellationToken.None);
            Assert.True(nightly.Catalog >= 3);
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.True(await db.ResearchKeywords.AnyAsync(k => k.Keyword == "bamboo shoe organizer" && k.Source == ResearchKeywordSource.Catalog));
            Assert.False(await db.ResearchKeywords.AnyAsync(k => k.Keyword == "poster one"));
        }
    }

    [Fact]
    public async Task A_tick_stops_at_its_window_even_when_zik_is_slower_than_the_pace()
    {
        await ResetAsync();
        await SeedKeywordsAsync(Enumerable.Range(1, 6).Select(i => Keyword($"slow keyword {i}")).ToArray());
        var start = Now;

        // Mỗi lần chờ nhịp 20 giây đẩy đồng hồ đi thật: lệnh 0 / 20 / 40 giây chạy, lệnh thứ tư rơi quá cửa sổ 50 giây.
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var runner = scope.ServiceProvider.GetRequiredService<ResearchRunner>();
            var result = await runner.RunAsync(60, TimeSpan.FromSeconds(50), (wait, _) => { _factory.Clock.Now += wait; return Task.CompletedTask; }, CancellationToken.None);
            Assert.Equal((3, "window"), (result.Keywords, result.StoppedBecause));
        }

        // ZIK chậm hơn nhịp (mỗi lệnh mất 30 giây): không phải chờ nhịp, vẫn dừng khi hết cửa sổ thay vì chạy tới 60 lệnh.
        _factory.Clock.Now = start.AddMinutes(5);
        _factory.FakeZik.KeywordRequests.Clear();
        _factory.FakeZik.BeforeKeyword = _ => _factory.Clock.Now += TimeSpan.FromSeconds(30);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var runner = scope.ServiceProvider.GetRequiredService<ResearchRunner>();
            var result = await runner.RunAsync(60, TimeSpan.FromSeconds(50), (_, _) => Task.CompletedTask, CancellationToken.None);
            Assert.Equal((2, "window"), (result.Keywords, result.StoppedBecause));
        }
    }

    private async Task<ResearchTickResult> RunAsync(int maxCalls = 50)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var runner = scope.ServiceProvider.GetRequiredService<ResearchRunner>();
        return await runner.RunAsync(maxCalls, TimeSpan.FromSeconds(50), (_, _) => Task.CompletedTask, CancellationToken.None);
    }

    private ResearchKeyword Keyword(string keyword, int priority = 0, DateTimeOffset? nextRunAt = null, DateTimeOffset? lastRunAt = null) => new()
    {
        Id = Guid.NewGuid(),
        Keyword = keyword,
        Source = ResearchKeywordSource.Manual,
        Priority = priority,
        NextRunAt = nextRunAt ?? Now.AddMinutes(-5),
        LastRunAt = lastRunAt,
        CreatedAt = Now.AddDays(-1)
    };

    private async Task SeedKeywordsAsync(params ResearchKeyword[] keywords)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.ResearchKeywords.AddRange(keywords);
        await db.SaveChangesAsync();
    }

    private async Task ResetAsync(int dailyCap = 3000)
    {
        _factory.FakeZik.Reset();
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.ResearchKeywords.RemoveRange(db.ResearchKeywords);
        db.ResearchSellers.RemoveRange(db.ResearchSellers);
        db.ResearchRuns.RemoveRange(db.ResearchRuns);
        db.ResearchDailyStats.RemoveRange(db.ResearchDailyStats);
        db.AgentTasks.RemoveRange(db.AgentTasks);
        db.TrendingItems.RemoveRange(db.TrendingItems);
        db.ZikConnections.RemoveRange(db.ZikConnections);
        await db.SaveChangesAsync();
        var connection = await db.GetZikConnectionAsync(CancellationToken.None);
        connection.ResearchDailyCap = dailyCap;
        await db.SaveChangesAsync();
    }
}

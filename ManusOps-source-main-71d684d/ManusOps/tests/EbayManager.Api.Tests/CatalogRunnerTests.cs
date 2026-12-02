using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Trending;
using EbayManager.Api.Features.Trending.Research;
using EbayManager.Api.Integrations.Zik;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

/// <summary>Trending phần 3: kéo kho Product Explorer theo danh mục + tìm hàng Amazon bằng ZIK (không trừ lượt), Best Selling 48 giờ.</summary>
public class CatalogRunnerTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public CatalogRunnerTests(CustomWebAppFactory factory) => _factory = factory;

    private DateTimeOffset Now => _factory.Clock.Now;

    [Fact]
    public async Task Sweep_pages_through_categories_and_price_bands_saves_amazon_dropship_listings_and_finds_amazon_sources()
    {
        await ResetAsync();
        var zik = _factory.FakeZik;
        var firstPage = Enumerable.Range(0, CatalogRunner.PageSize)
            .Select(i => FakeZikClient.Explorer($"5100000{i:00000}", 600 - i, 20m)).ToList();
        // Khóa "danh mục@giá từ": chỉ khoảng giá đầu ($10–20) có hàng.
        zik.ExplorerPages["Home & Garden@10"] = [firstPage, [FakeZikClient.Explorer("520000000001", 40, 25m, title: "Solar Wall Light Motion Sensor")]];
        zik.ExplorerPages["Pet Supplies@10"] = [[FakeZikClient.Explorer("530000000001", 90, 30m, "petshop", "Pet Carrier Backpack")]];
        zik.AmazonMatches["510000000000"] = new ZikAmazonMatch("B0FOUND001", "Amazon twin", 9.99m, null, true, false, 4.5m, 120);
        zik.AmazonMatches["510000000001"] = new ZikAmazonMatch("B0FOUND002", "Out of stock twin", 8m, null, false, true, 4m, 3);
        zik.ToolLimits["EbayPe"] = new Queue<ZikLimits>([new(98, 100, false), new(98, 100, false)]);

        // Home & Garden: $10–20 hai trang, 4 khoảng giá còn lại rỗng; rồi Pet Supplies $10–20.
        var explorer = await RunAsync(7, Lane(CatalogLane.Explorer));
        Assert.Equal([("Home & Garden", 10m, 20m, 1), ("Home & Garden", 10m, 20m, 2), ("Home & Garden", 20m, 35m, 1), ("Home & Garden", 35m, 60m, 1),
                ("Home & Garden", 60m, 100m, 1), ("Home & Garden", 100m, 150m, 1), ("Pet Supplies", 10m, 20m, 1)],
            zik.ExplorerRequests.Select(r => (r.Query.Category!, r.Query.PriceMin!.Value, r.Query.PriceMax!.Value, r.Page)));
        Assert.Equal((7, "max_calls"), (explorer.ExplorerPages, explorer.StoppedBecause));
        var query = zik.ExplorerRequests[0].Query;
        Assert.True(query.AmazonUsOnly && query.ExcludeVero && query.ExcludeRisky);
        Assert.Equal(10, query.SalesMin!.Value);

        // Luồng Amazon theo điểm: 3 sản phẩm điểm cao nhất (thiếu Amazon → hỏi thêm Walmart).
        var amazon = await RunAsync(3, Lane(CatalogLane.Amazon, 1));
        Assert.Equal(3, zik.AmazonRequests.Count);
        Assert.Equal((3, 2, 1), (amazon.AmazonChecks, amazon.AmazonFound, amazon.WalmartChecks));

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(CatalogRunner.PageSize + 2, await db.TrendingItems.CountAsync(i => i.Origin == TrendingOrigin.ZikExplorer));
            var solar = await db.TrendingItems.SingleAsync(i => i.EbayItemId == "520000000001");
            Assert.Equal((TrendingSupplier.AmazonUS, 40, 30, 10), (solar.Supplier, solar.Sales!.Value, solar.SalesWindowDays!.Value, solar.Sales7d!.Value));
            Assert.Null(solar.SupplierItemId);

            var twin = await db.TrendingItems.SingleAsync(i => i.EbayItemId == "510000000000");
            Assert.Equal(("B0FOUND001", "ZIK", true, true), (twin.SupplierItemId, twin.SupplierFoundBy, twin.SupplierPrime!.Value, twin.SupplierInStock!.Value));
            Assert.Equal("https://www.amazon.com/dp/B0FOUND001", twin.SupplierUrl);
            Assert.NotNull(twin.Profit); // 20 × 0,8675 − 0,30 − 9,99
            Assert.Equal(Now, twin.SupplierCheckedAt);
            var outOfStock = await db.TrendingItems.SingleAsync(i => i.EbayItemId == "510000000001");
            Assert.False(outOfStock.SupplierInStock);
            Assert.True(outOfStock.Score < twin.Score); // hết hàng Amazon bị trừ điểm
            Assert.Equal(1, await db.TrendingItems.CountAsync(i => i.SupplierCheckedAt != null && i.SupplierItemId == null));

            Assert.Equal(7, await db.ResearchRuns.CountAsync(r => r.Source == ResearchRunSource.ZikExplorer));
            Assert.Contains(await db.ResearchRuns.Select(r => r.ReportedBy).ToListAsync(), r => r == "Home & Garden · $20–35 · trang 1");
            // Shop đang dropship bán ≥20/30 ngày → theo dõi bằng Competitor Research.
            var shops = await db.ResearchSellers.Where(s => s.Source == ResearchSellerSource.Explorer).ToListAsync();
            Assert.Contains(shops, s => s.SellerName == "dropper" && s.SourceDetail == "Dropship Amazon · Home & Garden");
            Assert.Contains(shops, s => s.SellerName == "petshop");
            var connection = await db.ZikConnections.SingleAsync();
            Assert.Equal((6, 1, 98), (connection.ExplorerCategoryIndex, connection.ExplorerPage, connection.ExplorerSearchesLeftAtStart!.Value));
            Assert.Null(connection.ExplorerSweepFinishedAt);
            Assert.Equal(7 + 3 + 1, connection.CatalogCallsToday); // + 1 lệnh Walmart cho sản phẩm Amazon không có
        }

        // Hết vòng: bước rỗng đi nhanh, vòng ghi mốc xong; lượt sau không còn Explorer tới 20 giờ sau.
        await RunAsync(1000, Lane(CatalogLane.Explorer));
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var connection = await scope.ServiceProvider.GetRequiredService<AppDbContext>().ZikConnections.SingleAsync();
            Assert.Equal(Now, connection.ExplorerSweepFinishedAt);
            Assert.True(connection.ExplorerEnabled);
            // 22 danh mục × 5 khoảng giá × (Amazon, Walmart) + trang 2 của Home & Garden $10–20.
            Assert.Equal(CatalogRunner.SweepSteps(connection) + 1, zik.ExplorerRequests.Count);
        }

        Assert.Equal(220 + 1, zik.ExplorerRequests.Count);
        Assert.Equal(CatalogRunner.Categories.Length * 5, zik.ExplorerRequests.Count(r => r.Query.WalmartOnly && !r.Query.AmazonUsOnly));
        zik.ExplorerRequests.Clear();
        Assert.Equal("no_work", (await RunAsync(5, Lane(CatalogLane.Explorer))).StoppedBecause);
        Assert.Empty(zik.ExplorerRequests);
    }

    [Fact]
    public void Price_bands_split_the_settings_range_at_fixed_edges()
    {
        Assert.Equal([(10m, 20m), (20m, 35m), (35m, 60m), (60m, 100m), (100m, 150m)], CatalogRunner.PriceBands(10m, 150m));
        Assert.Equal([(15m, 20m), (20m, 30m)], CatalogRunner.PriceBands(15m, 30m));
        Assert.Equal([(5m, 12m)], CatalogRunner.PriceBands(5m, 12m));
    }

    [Fact]
    public async Task Lanes_run_together_without_checking_the_same_item_twice_and_the_tick_counts_every_call()
    {
        await ResetAsync(c => c.ExplorerEnabled = false);
        var zik = _factory.FakeZik;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            for (var i = 0; i < 12; i++)
            {
                db.TrendingItems.Add(Item($"76000000{i:0000}", i % 3 == 0 ? TrendingOrigin.ZikKeyword : TrendingOrigin.ZikExplorer, TrendingSupplier.AmazonUS, 50 + i));
            }

            for (var i = 0; i < 3; i++) db.TrendingItems.Add(Item($"77000000{i:0000}", TrendingOrigin.ZikExplorer, TrendingSupplier.Walmart, 10));
            db.TrendingItems.Add(Priced("780000000001", "B0PRICED78", TrendingStatus.New, 70, checkedAt: Now.AddDays(-2)));
            await db.SaveChangesAsync();
        }

        for (var i = 0; i < 12; i += 2) zik.AmazonMatches[$"76000000{i:0000}"] = new ZikAmazonMatch($"B0LANE{i:0000}", "twin", 9m, null, true, false, 4m, 10);
        zik.WalmartMatches["770000000001"] = new ZikAmazonMatch("555666777", "Walmart twin", 7m, null, null, false, null, null);
        zik.AmazonMatches["780000000001"] = new ZikAmazonMatch("B0PRICED78", "Same", 9.5m, null, true, false, 4m, 10);
        zik.YieldEachCall = true; // các luồng chạy xen nhau thật (không lần lượt)

        var result = await RunAsync(100, CatalogRunner.AllLanes, sequential: false);

        Assert.Equal("no_work", result.StoppedBecause);
        // Mỗi sản phẩm Amazon hỏi đúng một lần dù hai luồng cùng chạy; dòng Walmart chỉ hỏi Walmart.
        var amazonAsked = zik.AmazonRequests.Where(id => id.StartsWith("76", StringComparison.Ordinal)).ToList();
        Assert.Equal(12, amazonAsked.Count);
        Assert.Equal(12, amazonAsked.Distinct().Count());
        Assert.DoesNotContain(zik.AmazonRequests, id => id.StartsWith("77", StringComparison.Ordinal));
        Assert.Equal(3, zik.WalmartRequests.Count(id => id.StartsWith("77", StringComparison.Ordinal)));
        Assert.Equal((12, 6, 1, 1), (result.AmazonChecks, result.AmazonFound, result.WalmartFound, result.PricesRefreshed));
        await using var check = _factory.Services.CreateAsyncScope();
        var data = check.ServiceProvider.GetRequiredService<AppDbContext>();
        var connection = await data.ZikConnections.SingleAsync();
        // 12 Amazon + 6 Walmart dự phòng + 3 Walmart + 1 giá.
        Assert.Equal(22, connection.CatalogCallsToday);
        Assert.Equal(16, result.Calls); // lệnh Walmart dự phòng tính vào trần ngày, không tính là một lượt của luồng
        Assert.Equal("555666777", (await data.TrendingItems.SingleAsync(i => i.EbayItemId == "770000000001")).SupplierItemId);
    }

    [Fact]
    public async Task Walmart_rows_have_their_own_lane_even_when_many_amazon_rows_score_higher()
    {
        await ResetAsync(c => c.ExplorerEnabled = false);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            for (var i = 0; i < 5; i++) db.TrendingItems.Add(Item($"79000000{i:0000}", TrendingOrigin.ZikExplorer, TrendingSupplier.AmazonUS, 99));
            db.TrendingItems.Add(Item("791000000001", TrendingOrigin.ZikExplorer, TrendingSupplier.Walmart, 5));
            await db.SaveChangesAsync();
        }

        _factory.FakeZik.WalmartMatches["791000000001"] = new ZikAmazonMatch("1846072561", "Collagen Hair Support", 18.38m, "https://i5.walmartimages.com/a.jpg", null, false, null, null);

        var result = await RunAsync(1, Lane(CatalogLane.Walmart));

        Assert.Equal(["791000000001"], _factory.FakeZik.WalmartRequests);
        Assert.Empty(_factory.FakeZik.AmazonRequests);
        Assert.Equal((1, 1), (result.WalmartChecks, result.WalmartFound));
    }

    [Fact]
    public async Task Zik_rate_limit_stops_every_lane_without_pausing_the_catalog_for_30_minutes()
    {
        await ResetAsync(c => c.ExplorerEnabled = false);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.TrendingItems.AddRange(Item("792000000001", TrendingOrigin.ZikKeyword, TrendingSupplier.Unknown, 80),
                Item("792000000002", TrendingOrigin.ZikExplorer, TrendingSupplier.Walmart, 70));
            await db.SaveChangesAsync();
        }

        _factory.FakeZik.AmazonFailure = new ZikException("rate_limited", "ZIK báo gọi quá nhanh.");

        var result = await RunAsync(10, CatalogRunner.AllLanes);

        Assert.Equal("rate_limited", result.StoppedBecause);
        Assert.Single(_factory.FakeZik.AmazonRequests);
        Assert.Empty(_factory.FakeZik.WalmartRequests); // luồng Walmart (chạy sau) thấy tín hiệu dừng
        await using var check = _factory.Services.CreateAsyncScope();
        var data = check.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Null((await data.ZikConnections.SingleAsync()).CatalogPausedUntil);
        Assert.All(await data.TrendingItems.ToListAsync(), i => Assert.Null(i.SupplierCheckedAt)); // chưa tìm được → lượt sau tìm lại
    }

    [Fact]
    public async Task Daily_cap_is_shared_by_all_lanes()
    {
        await ResetAsync(c =>
        {
            c.ExplorerEnabled = false;
            c.CatalogDailyCap = 1_000;
            c.CatalogCallsToday = 998;
            c.CatalogCallsDate = DateOnly.FromDateTime(Now.UtcDateTime);
        });
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            for (var i = 0; i < 5; i++) db.TrendingItems.Add(Item($"79300000{i:0000}", TrendingOrigin.ZikExplorer, TrendingSupplier.Walmart, 50));
            await db.SaveChangesAsync();
        }

        var result = await RunAsync(10, CatalogRunner.AllLanes);

        Assert.Equal("daily_cap", result.StoppedBecause);
        Assert.Equal(2, _factory.FakeZik.WalmartRequests.Count);
        Assert.Equal("daily_cap", (await RunAsync(10, CatalogRunner.AllLanes)).StoppedBecause);
        Assert.Equal(2, _factory.FakeZik.WalmartRequests.Count);
    }

    [Fact]
    public async Task Walmart_is_searched_when_amazon_has_nothing_and_walmart_dropship_rows_go_straight_to_walmart()
    {
        await ResetAsync();
        var zik = _factory.FakeZik;
        zik.ExplorerPages["WAL:Home & Garden"] = [[FakeZikClient.Explorer("730000000001", 120, 25m, "walmartdropper", "Patio Umbrella Base") with { IsAmazonUs = false, IsWalmart = true }]];
        zik.WalmartMatches["730000000001"] = new ZikAmazonMatch("123456789", "Patio Umbrella Base 40lb", 14.97m, null, null, false, null, null);
        zik.WalmartMatches["740000000001"] = new ZikAmazonMatch("987654321", "Desk Lamp", 9.88m, null, null, false, null, null);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var connection = await db.ZikConnections.SingleAsync();
            // Vòng Amazon đã xong, đang ở lượt Walmart của Home & Garden.
            connection.ExplorerSweepStartedAt = Now;
            connection.ExplorerCategoryIndex = CatalogRunner.SweepSteps(connection) / 2;
            connection.ExplorerSearchesLeftAtStart = 9;
            connection.ExplorerBaselineAt = Now;
            var keywordRow = Item("740000000001", TrendingOrigin.ZikKeyword, TrendingSupplier.Unknown, 80);
            keywordRow.Status = TrendingStatus.Shortlisted;
            keywordRow.StatusChangedByUserId = Guid.NewGuid();
            db.TrendingItems.Add(keywordRow);
            await db.SaveChangesAsync();
        }

        await RunAsync(1, Lane(CatalogLane.Explorer));
        await RunAsync(4, Lane(CatalogLane.Amazon, 0), Lane(CatalogLane.Walmart));

        Assert.Equal(("Home & Garden", true, 10m), (zik.ExplorerRequests[0].Query.Category!, zik.ExplorerRequests[0].Query.WalmartOnly, zik.ExplorerRequests[0].Query.PriceMin!.Value));
        Assert.Equal(["740000000001"], zik.AmazonRequests); // dòng Walmart từ Explorer không hỏi Amazon
        Assert.Equal(["740000000001", "730000000001"], zik.WalmartRequests);
        await using var check = _factory.Services.CreateAsyncScope();
        var data = check.ServiceProvider.GetRequiredService<AppDbContext>();
        var lamp = await data.TrendingItems.SingleAsync(i => i.EbayItemId == "740000000001");
        Assert.Equal((TrendingSupplier.Walmart, "987654321", "https://www.walmart.com/ip/987654321", 9.88m), (lamp.Supplier, lamp.SupplierItemId, lamp.SupplierUrl, lamp.SupplierPrice!.Value));
        // Sản phẩm đã "Chọn" mà giờ mới có nguồn Walmart → không giao extension (walmart.com bị chặn), máy chủ tự nhập bằng dữ liệu ZIK.
        Assert.False(await data.AgentTasks.AnyAsync(t => t.Type == AgentTaskType.Import));
        Assert.True(WalmartZikImporter.Waiting(lamp));
        var umbrella = await data.TrendingItems.SingleAsync(i => i.EbayItemId == "730000000001");
        Assert.Equal((TrendingSupplier.Walmart, "123456789"), (umbrella.Supplier, umbrella.SupplierItemId));
    }

    [Fact]
    public async Task A_walmart_lookup_error_counts_as_not_found_and_keeps_the_catalog_running()
    {
        await ResetAsync(c => c.ExplorerEnabled = false);
        var zik = _factory.FakeZik;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.TrendingItems.AddRange(Item("750000000001", TrendingOrigin.ZikKeyword, TrendingSupplier.Unknown, 80),
                Item("750000000002", TrendingOrigin.ZikKeyword, TrendingSupplier.Unknown, 70),
                Item("750000000003", TrendingOrigin.ZikKeyword, TrendingSupplier.Unknown, 60));
            await db.SaveChangesAsync();
        }

        zik.WalmartFailure = new ZikException("http_error", "ZIK trả lỗi 404 ở thirdParty/FindItemOnWalmart.");

        var result = await RunAsync(5, CatalogRunner.AllLanes);

        Assert.Equal(3, zik.AmazonRequests.Count);
        Assert.Equal("no_work", result.StoppedBecause);
        await using var check = _factory.Services.CreateAsyncScope();
        var data = check.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Null((await data.ZikConnections.SingleAsync()).CatalogPausedUntil);
        Assert.All(await data.TrendingItems.ToListAsync(), i => Assert.Equal(Now, i.SupplierCheckedAt));
    }

    [Fact]
    public async Task Sweep_turns_explorer_off_when_zik_counts_our_searches()
    {
        await ResetAsync();
        _factory.FakeZik.ToolLimits["EbayPe"] = new Queue<ZikLimits>([new(98, 100, false), new(97, 100, false)]);

        await RunAsync(60, Lane(CatalogLane.Explorer));

        await using var scope = _factory.Services.CreateAsyncScope();
        var connection = await scope.ServiceProvider.GetRequiredService<AppDbContext>().ZikConnections.SingleAsync();
        Assert.False(connection.ExplorerEnabled);
        Assert.Contains("98 → 97", connection.ExplorerLastError);
        _factory.FakeZik.ExplorerRequests.Clear();
        Assert.Equal("no_work", (await RunAsync(5, CatalogRunner.AllLanes)).StoppedBecause);
        Assert.Empty(_factory.FakeZik.ExplorerRequests);
    }

    [Fact]
    public async Task A_failing_page_is_skipped_and_one_failing_lane_stops_alone()
    {
        await ResetAsync();
        _factory.FakeZik.ExplorerFailures["Home & Garden"] = new ZikException("http_error", "ZIK trả lỗi 502 ở productExplorer/ebay/search.");

        var result = await RunAsync(10, CatalogRunner.AllLanes);

        // Trang lỗi 2 lần → sang bước kế (khoảng giá kế); lỗi lần thứ 3 liền → luồng Explorer dừng, kho không nghỉ (luồng khác vẫn chạy).
        Assert.Equal("http_error", result.StoppedBecause);
        Assert.Equal([("Home & Garden", 10m), ("Home & Garden", 10m), ("Home & Garden", 20m)],
            _factory.FakeZik.ExplorerRequests.Select(r => (r.Query.Category!, r.Query.PriceMin!.Value)));
        await using var scope = _factory.Services.CreateAsyncScope();
        var connection = await scope.ServiceProvider.GetRequiredService<AppDbContext>().ZikConnections.SingleAsync();
        Assert.Null(connection.CatalogPausedUntil);
        Assert.Equal((1, 1), (connection.ExplorerCategoryIndex, connection.ExplorerPageFailures));
        Assert.Contains("502", connection.ExplorerLastError);
    }

    [Fact]
    public async Task Two_failing_lanes_pause_only_the_catalog_for_30_minutes()
    {
        await ResetAsync();
        _factory.FakeZik.ExplorerFailures["Home & Garden"] = new ZikException("http_error", "ZIK trả lỗi 502 ở productExplorer/ebay/search.");
        _factory.FakeZik.AmazonFailure = new ZikException("http_error", "ZIK trả lỗi 503 ở ThirdParty/FindItemOnAmazon.");
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            for (var i = 0; i < 4; i++) db.TrendingItems.Add(Item($"79400000{i:0000}", TrendingOrigin.ZikKeyword, TrendingSupplier.Unknown, 60));
            await db.SaveChangesAsync();
        }

        var result = await RunAsync(10, CatalogRunner.AllLanes);

        Assert.Equal("http_error", result.StoppedBecause);
        Assert.Equal(3, _factory.FakeZik.AmazonRequests.Count);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var connection = await scope.ServiceProvider.GetRequiredService<AppDbContext>().ZikConnections.SingleAsync();
            Assert.Equal(Now + ResearchRunner.ErrorPause, connection.CatalogPausedUntil);
            Assert.Null(connection.ResearchPausedUntil); // quét keyword không bị chặn
        }

        Assert.Equal("paused", (await RunAsync(5, CatalogRunner.AllLanes)).StoppedBecause);
    }

    [Fact]
    public async Task Amazon_lookups_alternate_so_keyword_items_are_not_starved_by_explorer_rows()
    {
        await ResetAsync(c => c.ExplorerEnabled = false);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.TrendingItems.AddRange(
                Item("700000000001", TrendingOrigin.ZikExplorer, TrendingSupplier.AmazonUS, 95),
                Item("700000000002", TrendingOrigin.ZikExplorer, TrendingSupplier.AmazonUS, 90),
                Item("700000000003", TrendingOrigin.ZikKeyword, TrendingSupplier.Unknown, 60),
                Item("700000000004", TrendingOrigin.ZikExplorer, TrendingSupplier.AmazonUS, null));
            await db.SaveChangesAsync();
        }

        await RunAsync(1, Lane(CatalogLane.Amazon, 0));
        await RunAsync(1, Lane(CatalogLane.Amazon, 1));
        await RunAsync(2, Lane(CatalogLane.Amazon, 1));

        // Luồng Amazon 1 ưu tiên dòng không đến từ Explorer; luồng 2 theo điểm (điểm trống xếp cuối).
        Assert.Equal(["700000000003", "700000000001", "700000000002", "700000000004"], _factory.FakeZik.AmazonRequests);
    }

    [Fact]
    public async Task Searches_baseline_is_retaken_after_the_server_yielded_to_the_browser()
    {
        await ResetAsync();
        var full = Enumerable.Range(0, CatalogRunner.PageSize).Select(i => FakeZikClient.Explorer($"8100000{i:00000}", 50, 20m)).ToList();
        _factory.FakeZik.ExplorerPages["Home & Garden"] = [full, full, full];
        _factory.FakeZik.ToolLimits["EbayPe"] = new Queue<ZikLimits>([new(98, 100, false), new(98, 100, false), new(95, 100, false)]);
        await RunAsync(1, Lane(CatalogLane.Explorer));

        // Minsu đăng nhập ZIK trên trình duyệt (máy chủ nhường) và tự bấm Search 3 lần → khi quay lại máy chủ lấy mốc mới, không tự tắt.
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            (await db.ZikConnections.SingleAsync()).SessionTakenAt = Now.AddSeconds(1);
            await db.SaveChangesAsync();
        }

        await RunAsync(1, Lane(CatalogLane.Explorer));

        await using var check = _factory.Services.CreateAsyncScope();
        var connection = await check.ServiceProvider.GetRequiredService<AppDbContext>().ZikConnections.SingleAsync();
        Assert.True(connection.ExplorerEnabled);
        Assert.Equal((95, 3), (connection.ExplorerSearchesLeftAtStart!.Value, connection.ExplorerPage));
    }

    [Fact]
    public async Task Daily_price_refresh_updates_shortlisted_amazon_prices_first_and_keeps_old_price_when_zik_matches_another_asin()
    {
        await ResetAsync(c => c.ExplorerEnabled = false);
        var zik = _factory.FakeZik;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.TrendingItems.AddRange(
                Priced("900000000001", "B0PRICED01", TrendingStatus.New, 90, checkedAt: Now.AddHours(-21)),
                Priced("900000000002", "B0PRICED02", TrendingStatus.Shortlisted, 40, checkedAt: Now.AddHours(-30)),
                Priced("900000000003", "B0PRICED03", TrendingStatus.New, 95, checkedAt: Now.AddHours(-2)), // mới kiểm — chưa tới hạn
                Priced("900000000004", "B0PRICED04", TrendingStatus.Dismissed, 99, checkedAt: null));
            await db.SaveChangesAsync();
        }

        zik.AmazonMatches["900000000002"] = new ZikAmazonMatch("B0PRICED02", "Same item", 11.49m, null, true, false, 4.6m, 300);
        zik.AmazonMatches["900000000001"] = new ZikAmazonMatch("B0SOMEOTHR", "Another item", 3m, null, false, false, 4m, 1);

        var result = await RunAsync(5, CatalogRunner.AllLanes);

        // Luồng giá: "Đã chọn" trước rồi điểm cao; hàng bỏ qua và hàng vừa kiểm không gọi.
        Assert.Equal(["900000000002", "900000000001"], zik.AmazonRequests);
        Assert.Equal(1, result.PricesRefreshed);
        await using var check = _factory.Services.CreateAsyncScope();
        var data = check.ServiceProvider.GetRequiredService<AppDbContext>();
        var chosen = await data.TrendingItems.SingleAsync(i => i.EbayItemId == "900000000002");
        Assert.Equal((11.49m, 9.99m, Now), (chosen.SupplierPrice!.Value, chosen.SupplierPreviousPrice!.Value, chosen.SupplierPriceAt!.Value));
        Assert.Equal(Math.Round(25m * 0.8675m - 0.30m - 11.49m, 2), chosen.Profit); // lãi tính lại theo giá mới
        Assert.True(chosen.SupplierPrime);
        var other = await data.TrendingItems.SingleAsync(i => i.EbayItemId == "900000000001");
        Assert.Equal((9.99m, "B0PRICED01", Now), (other.SupplierPrice!.Value, other.SupplierItemId, other.SupplierCheckedAt!.Value));
        Assert.Equal(Now.AddDays(-3), other.SupplierPriceAt); // giữ mốc giá cũ
    }

    [Fact]
    public async Task Rescore_brings_old_scores_to_the_current_formula_and_skips_closed_items()
    {
        await ResetAsync();
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var noAmazon = Item("990000000001", TrendingOrigin.ZikExplorer, TrendingSupplier.AmazonUS, 100);
            noAmazon.Sales = 900;
            noAmazon.SupplierCheckedAt = Now;
            var dismissed = Item("990000000002", TrendingOrigin.ZikExplorer, TrendingSupplier.AmazonUS, 100);
            dismissed.Status = TrendingStatus.Dismissed;
            db.TrendingItems.AddRange(noAmazon, dismissed);
            await db.SaveChangesAsync();
        }

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<ResearchSources>().RescoreOpenItemsAsync(CancellationToken.None));
        }

        await using var check = _factory.Services.CreateAsyncScope();
        var data = check.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.True((await data.TrendingItems.SingleAsync(i => i.EbayItemId == "990000000001")).Score < ResearchScoring.HotFrom);
        Assert.Equal(100, (await data.TrendingItems.SingleAsync(i => i.EbayItemId == "990000000002")).Score);
    }

    private TrendingItem Priced(string ebayItemId, string asin, TrendingStatus status, int score, DateTimeOffset? checkedAt) => new()
    {
        Id = Guid.NewGuid(),
        Supplier = TrendingSupplier.AmazonUS,
        SupplierItemId = asin,
        SupplierPrice = 9.99m,
        SupplierPriceAt = Now.AddDays(-3),
        SupplierCheckedAt = checkedAt,
        EbayItemId = ebayItemId,
        EbayUrl = TrendingMapper.EbayUrl(ebayItemId),
        EbayPrice = 25m,
        Sales = 40,
        Score = score,
        Status = status,
        Origin = TrendingOrigin.ZikAutopilot
    };

    private static TrendingItem Item(string ebayItemId, TrendingOrigin origin, TrendingSupplier supplier, int? score) => new()
    {
        Id = Guid.NewGuid(),
        Supplier = supplier,
        EbayItemId = ebayItemId,
        EbayUrl = TrendingMapper.EbayUrl(ebayItemId),
        EbayPrice = 25m,
        Sales = 50,
        Score = score,
        Origin = origin
    };

    [Fact]
    public async Task Yield_and_switch_off_skip_zik_entirely()
    {
        await ResetAsync(c => c.SessionYieldUntil = Now.AddHours(2));
        Assert.Equal("yielded", (await RunAsync(5, CatalogRunner.AllLanes)).StoppedBecause);
        await ResetAsync(c => c.ResearchEnabled = false);
        Assert.Equal("disabled", (await RunAsync(5, CatalogRunner.AllLanes)).StoppedBecause);
        Assert.Empty(_factory.FakeZik.ExplorerRequests);
        Assert.Empty(_factory.FakeZik.AmazonRequests);
    }

    [Fact]
    public async Task Best_selling_48h_adds_keywords_and_dropship_priced_listings_but_not_brand_stores()
    {
        await ResetAsync();
        _factory.FakeZik.BestSelling.AddRange(
        [
            new ZikBestSellingItem("610000000001", "adidas women Barreda Decode Shoes", 24m, 2946, "adidas_official", null),
            new ZikBestSellingItem("610000000002", "Kirkland Minoxidil 5% Extra Strength Men 6 Month Supply", 29.99m, 602, "dealhunter", null),
            new ZikBestSellingItem("610000000003", "Lenovo Yoga 7a 2-in-1 16 2K Touchscreen Laptop", 849.99m, 381, "bestbuy", null)
        ]);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ResearchSources>().RefreshFromZikAsync(CancellationToken.None);
        }

        await using var check = _factory.Services.CreateAsyncScope();
        var db = check.ServiceProvider.GetRequiredService<AppDbContext>();
        var items = await db.TrendingItems.Where(i => i.Origin == TrendingOrigin.ZikBestSelling).ToListAsync();
        var kept = Assert.Single(items);
        Assert.Equal(("610000000002", 602, 2, TrendingSupplier.Unknown), (kept.EbayItemId, kept.Sales!.Value, kept.SalesWindowDays!.Value, kept.Supplier));
        Assert.True(await db.ResearchKeywords.CountAsync(k => k.Source == ResearchKeywordSource.ZikBestSeller && k.SourceDetail == "Bán chạy 48 giờ trên eBay (ZIK)") >= 2);
    }

    private static (CatalogLane, int) Lane(CatalogLane lane, int slot = 0) => (lane, slot);

    private Task<CatalogTickResult> RunAsync(int maxCallsPerLane, params (CatalogLane, int)[] lanes) => RunAsync(maxCallsPerLane, lanes, sequential: true);

    /// <summary>Một lượt kéo kho; mặc định các luồng chạy lần lượt (thứ tự cố định để kiểm), <paramref name="sequential"/> = false như production.</summary>
    private async Task<CatalogTickResult> RunAsync(int maxCallsPerLane, IReadOnlyList<(CatalogLane, int)> lanes, bool sequential = true)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var runner = scope.ServiceProvider.GetRequiredService<CatalogRunner>();
        return await runner.RunAsync(maxCallsPerLane, TimeSpan.FromSeconds(50), CancellationToken.None, lanes, sequential);
    }

    private async Task ResetAsync(Action<ZikConnection>? configure = null)
    {
        _factory.FakeZik.Reset();
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.ResearchKeywords.RemoveRange(db.ResearchKeywords);
        db.ResearchSellers.RemoveRange(db.ResearchSellers);
        db.ResearchRuns.RemoveRange(db.ResearchRuns);
        db.AgentTasks.RemoveRange(db.AgentTasks);
        db.TrendingItems.RemoveRange(db.TrendingItems);
        db.ZikConnections.RemoveRange(db.ZikConnections);
        await db.SaveChangesAsync();
        var connection = await db.GetZikConnectionAsync(CancellationToken.None);
        configure?.Invoke(connection);
        await db.SaveChangesAsync();
    }
}

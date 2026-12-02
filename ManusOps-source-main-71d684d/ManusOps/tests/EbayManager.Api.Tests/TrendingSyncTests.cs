using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Trending;
using EbayManager.Api.Integrations.Zik;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

/// <summary>Trending ZIK phần 1: đồng bộ Trending + Autopilot vào TrendingItems (không trùng, giữ trạng thái, kéo lại lượt mới).</summary>
public class TrendingSyncTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public TrendingSyncTests(CustomWebAppFactory factory) => _factory = factory;

    [Fact]
    public async Task Not_configured_does_nothing()
    {
        await ResetAsync();
        _factory.FakeZik.Configured = false;
        _factory.FakeZik.Trending.Add(FakeZikClient.Product("100000000001"));

        var result = await SyncAsync();

        Assert.Equal(ZikSyncResult.Empty, result);
        await using var db = Db(out var scope);
        Assert.Empty(db.TrendingItems);
        Assert.Null((await db.ZikConnections.SingleAsync()).LastSyncError);
        scope.Dispose();
    }

    [Fact]
    public async Task Trending_rows_are_upserted_without_duplicates_and_status_is_kept()
    {
        await ResetAsync();
        _factory.FakeZik.Trending.Add(FakeZikClient.Product("100000000011", "B0ASIN0011", 51.99m, 3));
        _factory.FakeZik.Trending.Add(FakeZikClient.Product("100000000012", "B0ASIN0012"));
        _factory.FakeZik.TrendingSkipped = 1;

        var first = await SyncAsync();
        Assert.Equal((2, 0, 1), (first.Created, first.Updated, first.Skipped));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var item = await db.TrendingItems.SingleAsync(x => x.EbayItemId == "100000000011");
            Assert.Equal(TrendingSupplier.AmazonUS, item.Supplier);
            Assert.Equal(TrendingOrigin.ZikTrending, item.Origin);
            Assert.Equal("https://www.amazon.com/dp/B0ASIN0011", item.SupplierUrl);
            Assert.Equal("https://www.ebay.com/itm/100000000011", item.EbayUrl);
            Assert.Equal(51.99m, item.EbayPrice);
            item.Status = TrendingStatus.Dismissed;
            await db.SaveChangesAsync();
            var connection = await db.ZikConnections.SingleAsync();
            Assert.Equal(9, connection.AutopilotScansLeft);
            Assert.NotNull(connection.LastSyncAt);
        }

        _factory.Clock.Now = _factory.Clock.Now.AddHours(6);
        _factory.FakeZik.Trending[0] = FakeZikClient.Product("100000000011", "B0ASIN0011", 49.99m, 8);
        var second = await SyncAsync();
        Assert.Equal((0, 2), (second.Created, second.Updated));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(2, await db.TrendingItems.CountAsync());
            var item = await db.TrendingItems.SingleAsync(x => x.EbayItemId == "100000000011");
            Assert.Equal(TrendingStatus.Dismissed, item.Status);
            Assert.Equal(2, item.TimesSeen);
            Assert.Equal(8, item.Sales);
            Assert.Equal(49.99m, item.EbayPrice);
            Assert.Equal(_factory.Clock.Now, item.LastSeenAt);
            Assert.True(item.LastSeenAt > item.FirstSeenAt);
        }
    }

    [Fact]
    public async Task Autopilot_scans_are_paged_and_old_complete_scans_are_skipped()
    {
        await ResetAsync();
        var now = _factory.Clock.Now;
        _factory.FakeZik.Scans.Add(new ZikAutopilotScan(501, "Recent US", "US", 120, 30, now.AddHours(-2), true));
        _factory.FakeZik.Scans.Add(new ZikAutopilotScan(502, "Old Walmart", "WAL", 1, 14, now.AddDays(-10), true));
        _factory.FakeZik.ScanRows[501] = Enumerable.Range(0, 120).Select(i => FakeZikClient.Row(501, $"2000000{i:00000}", asin: $"B0AUTO{i:0000}")).ToList();
        _factory.FakeZik.ScanRows[502] = [FakeZikClient.Row(502, "300000000001", supplier: "WAL")];

        var first = await SyncAsync();

        Assert.Equal(120 + 1, first.Created);
        Assert.Equal(2, first.ScansPulled);
        Assert.Equal([(501L, 0), (501L, 50), (501L, 100), (502L, 0)], _factory.FakeZik.PageRequests);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var walmart = await db.TrendingItems.SingleAsync(x => x.EbayItemId == "300000000001");
            Assert.Equal(TrendingSupplier.Walmart, walmart.Supplier);
            Assert.Equal("123456789", walmart.SupplierItemId);
            Assert.Equal(14, walmart.SalesWindowDays);
            var amazon = await db.TrendingItems.SingleAsync(x => x.EbayItemId == "200000000000");
            Assert.Equal((TrendingOrigin.ZikAutopilot, 501L, 29.97m, 600m), (amazon.Origin, amazon.OriginRef!.Value, amazon.SupplierPrice!.Value, amazon.SellThroughPercent!.Value));
            var scans = await db.ZikScans.OrderBy(x => x.ZikScanId).ToListAsync();
            Assert.Equal([120, 1], scans.Select(x => x.ItemsPulled));
        }

        _factory.FakeZik.PageRequests.Clear();
        await SyncAsync();
        // Lượt tạo < 48 giờ được kéo lại (đang chạy có thể còn ra thêm); lượt cũ đã đủ thì bỏ qua.
        Assert.DoesNotContain(_factory.FakeZik.PageRequests, r => r.ScanId == 502);
        Assert.Contains(_factory.FakeZik.PageRequests, r => r.ScanId == 501);
    }

    [Fact]
    public async Task Trending_seen_after_autopilot_keeps_supplier_data_and_counts_once()
    {
        await ResetAsync();
        var now = _factory.Clock.Now;
        _factory.FakeZik.Scans.Add(new ZikAutopilotScan(601, "Mix", "US", 1, 30, now.AddHours(-1), true));
        _factory.FakeZik.ScanRows[601] = [FakeZikClient.Row(601, "400000000001", asin: "B0MIXED001", supplierPrice: 12.34m)];
        _factory.FakeZik.Trending.Add(FakeZikClient.Product("400000000001", "B0MIXED001", 25m));

        var result = await SyncAsync();

        Assert.Equal((1, 0), (result.Created, result.Updated));
        await using var db = Db(out var scope);
        var item = await db.TrendingItems.SingleAsync(x => x.EbayItemId == "400000000001");
        Assert.Equal(TrendingOrigin.ZikAutopilot, item.Origin);
        Assert.Equal(12.34m, item.SupplierPrice);
        Assert.Equal(1, item.TimesSeen);
        scope.Dispose();
    }

    [Fact]
    public async Task Third_party_links_are_rebuilt_or_dropped_and_app_scans_are_marked()
    {
        await ResetAsync();
        var now = _factory.Clock.Now;
        _factory.FakeZik.Scans.Add(new ZikAutopilotScan(701, "ManusOps · ManusOps Amazon · 09/10", "US", 1, 30, now.AddDays(-5), true));
        var row = FakeZikClient.Row(701, "500000000001", asin: "B0SAFE0001") with
        {
            EbayUrl = "https://evil.example/itm/500000000001",
            SupplierUrl = "javascript:alert(1)",
            EbayImageUrl = "http://i.ebayimg.com/x.jpg",
            SupplierImageUrl = "https://m.media-amazon.com/ok.jpg"
        };
        _factory.FakeZik.ScanRows[701] = [row];
        _factory.FakeZik.Trending.Add(FakeZikClient.Product("500000000002", asin: "B0TOO-LONG-ASIN-FROM-ZIK-0000000000000000000000"));

        await SyncAsync();

        await using var db = Db(out var scope);
        var item = await db.TrendingItems.SingleAsync(x => x.EbayItemId == "500000000001");
        Assert.Equal("https://www.ebay.com/itm/500000000001", item.EbayUrl);
        Assert.Equal("https://www.amazon.com/dp/B0SAFE0001", item.SupplierUrl);
        Assert.Null(item.EbayImageUrl);
        Assert.Equal("https://m.media-amazon.com/ok.jpg", item.SupplierImageUrl);
        var trending = await db.TrendingItems.SingleAsync(x => x.EbayItemId == "500000000002");
        Assert.Null(trending.SupplierItemId); // ASIN sai dạng → bỏ, không làm tràn cột
        Assert.Null(trending.SupplierUrl);
        // Lượt có tiền tố tên của app luôn được đánh dấu, kể cả khi lúc bắt đầu chưa đọc lại được danh sách.
        Assert.True((await db.ZikScans.SingleAsync(x => x.ZikScanId == 701)).StartedByApp);
        scope.Dispose();
    }

    [Fact]
    public async Task Zik_error_is_recorded_and_not_thrown()
    {
        await ResetAsync();
        _factory.FakeZik.Fail = new ZikException("login_failed", "ZIK từ chối đăng nhập — kiểm ZIK_EMAIL / ZIK_PASSWORD.");

        var result = await SyncAsync();

        Assert.Equal(ZikSyncResult.Empty, result);
        await using var db = Db(out var scope);
        var connection = await db.ZikConnections.SingleAsync();
        Assert.Contains("từ chối đăng nhập", connection.LastSyncError);
        Assert.Equal("login_failed", connection.LastSyncErrorCode);
        Assert.Null(connection.LastSyncAt);
        scope.Dispose();
    }

    private async Task<ZikSyncResult> SyncAsync()
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ZikService>().SyncAsync(CancellationToken.None);
    }

    private AppDbContext Db(out IServiceScope scope)
    {
        scope = _factory.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<AppDbContext>();
    }

    private async Task ResetAsync()
    {
        _factory.FakeZik.Reset();
        _factory.Clock.Now = DateTimeOffset.UtcNow;
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.TrendingItems.RemoveRange(db.TrendingItems);
        db.ZikScans.RemoveRange(db.ZikScans);
        db.ZikConnections.RemoveRange(db.ZikConnections);
        await db.SaveChangesAsync();
    }
}

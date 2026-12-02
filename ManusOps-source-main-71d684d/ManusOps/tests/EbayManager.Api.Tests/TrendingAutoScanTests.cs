using EbayManager.Api.Common.Errors;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Trending;
using EbayManager.Api.Integrations.Zik;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

/// <summary>Trending ZIK phần 1: tự quét Autopilot theo lịch luôn chừa lượt cho người; quét tay được dùng tới lượt cuối.</summary>
public class TrendingAutoScanTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public TrendingAutoScanTests(CustomWebAppFactory factory) => _factory = factory;

    [Fact]
    public async Task Disabled_or_not_due_does_not_scan()
    {
        await ResetAsync(c => c.AutoScanEnabled = false);
        Assert.False(await AutoScanAsync());

        await ResetAsync(c => c.LastAutoScanAt = _factory.Clock.Now.AddDays(-2));
        Assert.False(await AutoScanAsync());

        Assert.Empty(_factory.FakeZik.StartedScans);
    }

    [Fact]
    public async Task First_auto_scan_waits_24_hours_after_the_first_zik_login()
    {
        await ResetAsync(c => c.ConnectedSince = _factory.Clock.Now.AddHours(-20));
        Assert.False(await AutoScanAsync());

        await ResetAsync(c => c.ConnectedSince = null);
        Assert.False(await AutoScanAsync());

        Assert.Empty(_factory.FakeZik.StartedScans);
    }

    [Fact]
    public async Task Spent_scan_is_recorded_even_when_reading_the_scan_list_fails()
    {
        await ResetAsync();
        _factory.FakeZik.FailScanListAfterStart = true;

        Assert.True(await AutoScanAsync());

        Assert.Single(_factory.FakeZik.StartedScans);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var connection = await db.ZikConnections.SingleAsync();
        Assert.Equal(_factory.Clock.Now, connection.LastAutoScanAt); // hôm sau không quét lại
        Assert.Equal(8, connection.AutopilotScansLeft);

        // Quét tay cũng vậy: ZIK đã nhận lệnh thì trả thành công + ghi audit, không bắt người bấm lại.
        var before = await db.AuditLogs.CountAsync(a => a.Action == "trending.scan");
        var started = await ManualAsync();
        Assert.StartsWith("ManusOps · ", started.Name);
        using var check = _factory.Services.CreateScope();
        Assert.Equal(before + 1, await check.ServiceProvider.GetRequiredService<AppDbContext>().AuditLogs.CountAsync(a => a.Action == "trending.scan"));
    }

    [Fact]
    public async Task Reconnect_clears_the_stored_cookie_and_cooldown()
    {
        await ResetAsync(c =>
        {
            c.LoginBlocked = true;
            c.LastLoginAt = _factory.Clock.Now.AddMinutes(-5);
            c.EncryptedCookies = "v1.stale.cookie.value";
            c.LastSyncErrorCode = "login_cooldown";
        });

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var admin = await db.Users.FirstAsync(u => u.Email == CustomWebAppFactory.AdminEmail);
            await scope.ServiceProvider.GetRequiredService<ZikService>().ReconnectAsync(admin, CancellationToken.None);
        }

        Assert.Equal(1, _factory.FakeZik.EnsureSessionCalls);
        using var check = _factory.Services.CreateScope();
        var connection = await check.ServiceProvider.GetRequiredService<AppDbContext>().ZikConnections.SingleAsync();
        Assert.Equal((false, (DateTimeOffset?)null, (string?)null, (string?)null), (connection.LoginBlocked, connection.LastLoginAt, connection.EncryptedCookies, connection.LastSyncErrorCode));
    }

    [Fact]
    public async Task Keeps_the_reserve_and_respects_limit_reached()
    {
        await ResetAsync();
        _factory.FakeZik.Limits = new ZikLimits(3, 10, false);
        Assert.False(await AutoScanAsync());

        _factory.FakeZik.Limits = new ZikLimits(8, 10, true);
        Assert.False(await AutoScanAsync());

        Assert.Empty(_factory.FakeZik.StartedScans);
        using var scope = _factory.Services.CreateScope();
        var connection = await scope.ServiceProvider.GetRequiredService<AppDbContext>().ZikConnections.SingleAsync();
        Assert.Equal(8, connection.AutopilotScansLeft);
    }

    [Fact]
    public async Task Due_scan_uses_saved_filters_and_marks_the_scan_as_started_by_app()
    {
        await ResetAsync(c =>
        {
            c.LastAutoScanAt = _factory.Clock.Now.AddDays(-3).AddMinutes(30); // cron chạy sớm vài phút vẫn tính là tới hạn
            c.AutoScanFiltersJson = ZikConnectionAccess.SerializeFilters(new ZikAutopilotFilters { Name = "Amazon nới", PriceFrom = 20, PriceTo = 120 });
        });
        _factory.FakeZik.Limits = new ZikLimits(9, 10, false);

        Assert.True(await AutoScanAsync());

        var (filters, name) = Assert.Single(_factory.FakeZik.StartedScans);
        Assert.Equal((20m, 120m, "US"), (filters.PriceFrom, filters.PriceTo, filters.Supplier));
        Assert.Equal($"ManusOps · Amazon nới · {_factory.Clock.Now:dd/MM}", name);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var connection = await db.ZikConnections.SingleAsync();
        Assert.Equal(_factory.Clock.Now, connection.LastAutoScanAt);
        Assert.Equal(8, connection.AutopilotScansLeft);
        var scan = await db.ZikScans.SingleAsync();
        Assert.True(scan.StartedByApp);
        Assert.Equal(name, scan.Name);
        Assert.Contains("Amazon nới", scan.FiltersJson);
    }

    [Fact]
    public async Task Manual_scan_may_use_the_reserve_but_not_an_empty_quota()
    {
        await ResetAsync();
        _factory.FakeZik.Limits = new ZikLimits(2, 10, false);

        var started = await ManualAsync();
        Assert.Equal(1, started.ScansLeft);
        Assert.Single(_factory.FakeZik.StartedScans);

        _factory.FakeZik.Limits = new ZikLimits(0, 10, true);
        var error = await Assert.ThrowsAsync<AppException>(ManualAsync);
        Assert.Equal(409, error.StatusCode);
        Assert.Single(_factory.FakeZik.StartedScans);

        using var scope = _factory.Services.CreateScope();
        Assert.True(await scope.ServiceProvider.GetRequiredService<AppDbContext>().AuditLogs.AnyAsync(a => a.Action == "trending.scan"));
    }

    [Fact]
    public async Task Zik_failure_during_auto_scan_is_recorded()
    {
        await ResetAsync();
        _factory.FakeZik.Fail = new ZikException("login_cooldown", "Vừa đăng nhập ZIK lúc 08:00 UTC.");

        Assert.False(await AutoScanAsync());

        using var scope = _factory.Services.CreateScope();
        var connection = await scope.ServiceProvider.GetRequiredService<AppDbContext>().ZikConnections.SingleAsync();
        Assert.StartsWith("Tự quét:", connection.LastSyncError);
        Assert.Null(connection.LastAutoScanAt);
    }

    private async Task<bool> AutoScanAsync()
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ZikService>().RunAutoScanAsync(CancellationToken.None);
    }

    private async Task<ZikScanStarted> ManualAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var admin = await db.Users.FirstAsync(u => u.Email == CustomWebAppFactory.AdminEmail);
        return await scope.ServiceProvider.GetRequiredService<ZikService>().StartManualScanAsync(admin, CancellationToken.None);
    }

    private async Task ResetAsync(Action<ZikConnection>? configure = null)
    {
        _factory.FakeZik.Reset();
        _factory.Clock.Now = DateTimeOffset.UtcNow;
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.ZikScans.RemoveRange(db.ZikScans);
        db.ZikConnections.RemoveRange(db.ZikConnections);
        await db.SaveChangesAsync();
        var connection = await db.GetZikConnectionAsync(CancellationToken.None);
        connection.ConnectedSince = _factory.Clock.Now.AddDays(-2); // đã qua 24 giờ chờ lần đầu
        configure?.Invoke(connection);
        await db.SaveChangesAsync();
    }
}

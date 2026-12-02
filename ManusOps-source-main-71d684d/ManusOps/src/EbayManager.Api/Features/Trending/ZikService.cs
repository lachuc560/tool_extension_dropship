using System.Text.Json;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Integrations.Zik;
using Hangfire;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Trending;

public record ZikSyncResult(int Created, int Updated, int Skipped, int ScansPulled)
{
    public static ZikSyncResult Empty { get; } = new(0, 0, 0, 0);
}

public record ZikScanStarted(string Name, int ScansLeft);

/// <summary>
/// Đồng bộ ZIK → TrendingItems, tự quét Autopilot theo lịch (luôn chừa lượt cho người), quét tay, kết nối lại.
/// Lỗi ZIK không ném ra job: ghi LastSyncError để trang hiện, Hangfire khỏi thử dồn.
/// </summary>
public class ZikService
{
    public const string AmazonSource = "amazon.com";
    private const int PageSize = 50;
    private const int MaxPagesPerScan = 20;
    private static readonly TimeSpan RecentScanWindow = TimeSpan.FromHours(48);
    private static readonly TimeSpan FirstScanGrace = TimeSpan.FromHours(24);

    private readonly AppDbContext _db;
    private readonly IZikClient _zik;
    private readonly TrendingItemStore _items;
    private readonly IBackgroundJobClient _jobs;
    private readonly ILogger<ZikService> _logger;
    private readonly TimeProvider _time;

    public ZikService(AppDbContext db, IZikClient zik, TrendingItemStore items, IBackgroundJobClient jobs, ILogger<ZikService> logger, TimeProvider time)
    {
        _db = db;
        _zik = zik;
        _items = items;
        _jobs = jobs;
        _logger = logger;
        _time = time;
    }

    public async Task<ZikSyncResult> SyncAsync(CancellationToken cancellationToken)
    {
        var connection = await _db.GetZikConnectionAsync(cancellationToken);
        if (!_zik.IsConfigured) return ZikSyncResult.Empty;

        var now = _time.GetUtcNow();
        if (ZikYield.ActiveUntil(connection, now) is not null) return ZikSyncResult.Empty; // đang nhường phiên cho trình duyệt
        var tally = new Tally();
        try
        {
            var limits = await _zik.GetLimitsAsync("AutoPilot", cancellationToken);
            ApplyLimits(connection, limits, now);

            var trending = await _zik.GetTrendingProductsAsync(AmazonSource, cancellationToken);
            tally.Skipped += trending.SkippedRows;
            await UpsertAsync(trending.Items.Select(TrendingMapper.FromTrending).ToList(), now, tally, cancellationToken);

            foreach (var scan in await _zik.GetAutopilotScansAsync(cancellationToken))
            {
                var scanRow = await UpsertScanAsync(scan, startedByApp: false, filtersJson: null, cancellationToken);
                if (scanRow.ItemsPulled >= scan.ItemFound && scan.CreatedAt < now - RecentScanWindow) continue;
                await PullScanAsync(scan, scanRow, now, tally, cancellationToken);
            }

            connection.LastSyncAt = now;
            connection.LastSyncError = null;
            connection.LastSyncErrorCode = null;
        }
        catch (ZikException ex) when (ex.IsSessionYield)
        {
            // Minsu vừa đăng nhập ZIK trên trình duyệt giữa lượt: dữ liệu đã lưu tới đâu giữ tới đó, không coi là lỗi.
            _logger.LogInformation("Đồng bộ ZIK dừng giữa chừng: {Message}", ex.Message);
        }
        catch (ZikException ex)
        {
            _logger.LogWarning("Đồng bộ ZIK dừng ({Code}): {Message}", ex.Code, ex.Message);
            connection.LastSyncError = Shorten(ex.Message);
            connection.LastSyncErrorCode = ex.Code;
        }
        catch (DbUpdateException ex)
        {
            // Dữ liệu ZIK vượt cột hoặc va chạm với lượt khác — bỏ thay đổi dở, vẫn ghi lỗi lên trang thay vì im lặng.
            _logger.LogError(ex, "Đồng bộ ZIK không lưu được dữ liệu");
            _db.ChangeTracker.Clear();
            connection = await _db.GetZikConnectionAsync(cancellationToken);
            connection.LastSyncError = "Không lưu được dữ liệu ZIK vào hệ thống (xem log máy chủ). Lượt sau sẽ thử lại.";
            connection.LastSyncErrorCode = "db_error";
        }

        var result = new ZikSyncResult(tally.Upsert.Created, tally.Upsert.Updated, tally.Skipped, tally.ScansPulled);
        connection.LastSyncStatsJson = JsonSerializer.Serialize(result);
        connection.UpdatedAt = now;
        await _db.SaveChangesAsync(cancellationToken);
        return result;
    }

    /// <summary>Lịch hằng ngày: chỉ quét khi bật, đã tới hạn, và số lượt còn lớn hơn số lượt chừa cho người.</summary>
    public async Task<bool> RunAutoScanAsync(CancellationToken cancellationToken)
    {
        var connection = await _db.GetZikConnectionAsync(cancellationToken);
        if (!_zik.IsConfigured || !connection.AutoScanEnabled) return false;

        var now = _time.GetUtcNow();
        // Lần đầu: chờ 24 giờ sau khi máy chủ đăng nhập ZIK được để Minsu kiểm phiên trình duyệt còn sống trước khi tốn lượt.
        if (connection.ConnectedSince is not { } since || now - since < FirstScanGrace) return false;
        // Trừ 1 giờ để cron cố định mỗi ngày không lệch sang hôm sau vì vài phút chạy chậm.
        if (connection.LastAutoScanAt is { } last && now - last < TimeSpan.FromDays(connection.AutoScanEveryDays) - TimeSpan.FromHours(1)) return false;
        if (ZikYield.ActiveUntil(connection, now) is not null) return false;

        try
        {
            var limits = await _zik.GetLimitsAsync("AutoPilot", cancellationToken);
            ApplyLimits(connection, limits, now);
            if (limits.LimitReached || limits.ScansLeft <= connection.AutoScanReserve)
            {
                await _db.SaveChangesAsync(cancellationToken);
                return false;
            }

            await StartScanCoreAsync(connection, limits, now, afterStart: () => connection.LastAutoScanAt = now, cancellationToken);
            ScheduleSync(TimeSpan.FromHours(2));
            return true;
        }
        catch (ZikException ex) when (ex.IsSessionYield)
        {
            _logger.LogInformation("Tự quét ZIK để lần sau: {Message}", ex.Message);
            await _db.SaveChangesAsync(cancellationToken);
            return false;
        }
        catch (ZikException ex)
        {
            _logger.LogWarning("Tự quét ZIK không chạy ({Code}): {Message}", ex.Code, ex.Message);
            connection.LastSyncError = Shorten($"Tự quét: {ex.Message}");
            await _db.SaveChangesAsync(cancellationToken);
            return false;
        }
    }

    /// <summary>Người bấm "Quét mới": được dùng tới lượt cuối (không giữ reserve), nhưng hết lượt thì từ chối.</summary>
    public async Task<ZikScanStarted> StartManualScanAsync(User actor, CancellationToken cancellationToken)
    {
        var connection = await _db.GetZikConnectionAsync(cancellationToken);
        EnsureConfigured();
        var now = _time.GetUtcNow();
        if (ZikYield.ActiveUntil(connection, now) is { } until) throw ZikYield.Conflict(until);
        try
        {
            var limits = await _zik.GetLimitsAsync("AutoPilot", cancellationToken);
            ApplyLimits(connection, limits, now);
            if (limits.LimitReached || limits.ScansLeft <= 0)
            {
                await _db.SaveChangesAsync(cancellationToken);
                throw new AppException(409, "Gói ZIK đã hết lượt Autopilot trong kỳ này.", "zik_no_scans");
            }

            var name = await StartScanCoreAsync(connection, limits, now, afterStart: () => _db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actor.Id,
                Action = "trending.scan",
                EntityType = "ZikScan",
                MetadataJson = JsonSerializer.Serialize(new { name = ScanName(ZikConnectionAccess.ReadFilters(connection), now), scansLeft = Math.Max(0, limits.ScansLeft - 1) })
            }), cancellationToken);
            ScheduleSync(TimeSpan.FromMinutes(10));
            return new ZikScanStarted(name, connection.AutopilotScansLeft ?? 0);
        }
        catch (ZikException ex)
        {
            throw ToAppException(ex, connection);
        }
    }

    /// <summary>Bỏ khóa đăng nhập + giãn cách + nhường phiên rồi đăng nhập ngay (sau khi sửa .env, hoặc "Lấy lại phiên ngay" — đẩy phiên trình duyệt ra).</summary>
    public async Task ReconnectAsync(User actor, CancellationToken cancellationToken)
    {
        var connection = await _db.GetZikConnectionAsync(cancellationToken);
        EnsureConfigured();
        connection.LoginBlocked = false;
        connection.SessionYieldUntil = null;
        connection.LastLoginAt = null;
        connection.LastLoginError = null;
        connection.EncryptedAccessToken = null;
        connection.AccessTokenExpiresAt = null;
        connection.EncryptedCookies = null; // cookie hỏng cũng làm kẹt phiên — bắt đầu lại sạch
        connection.LastSyncErrorCode = null;
        _db.AuditLogs.Add(new AuditLog { Id = Guid.NewGuid(), ActorUserId = actor.Id, Action = "trending.zik_reconnect", EntityType = "ZikConnection", EntityId = connection.Id.ToString() });
        await _db.SaveChangesAsync(cancellationToken);
        try
        {
            await _zik.EnsureSessionAsync(cancellationToken);
        }
        catch (ZikException ex)
        {
            throw ToAppException(ex, connection);
        }
    }

    public void ScheduleSync(TimeSpan delay)
    {
        try
        {
            _jobs.Schedule<ZikSyncJob>(job => job.Execute(), delay);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Không xếp được lượt đồng bộ ZIK");
        }
    }

    /// <summary>
    /// Bắt đầu lượt quét. Ngay khi ZIK nhận lệnh (đã tốn lượt) thì ghi nhận và lưu (<paramref name="afterStart"/>: mốc tự quét / audit)
    /// trước mọi bước khác — đọc lại danh sách để đánh dấu lượt chỉ là "cố gắng", hỏng không làm mất dấu lượt đã tốn.
    /// </summary>
    private async Task<string> StartScanCoreAsync(ZikConnection connection, ZikLimits limits, DateTimeOffset now, Action afterStart, CancellationToken cancellationToken)
    {
        var filters = ZikConnectionAccess.ReadFilters(connection);
        var name = ScanName(filters, now);
        await _zik.StartAutopilotScanAsync(filters, name, cancellationToken);
        connection.AutopilotScansLeft = Math.Max(0, limits.ScansLeft - 1);
        afterStart();
        await _db.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Đã bắt đầu lượt Autopilot {Name}, còn {Left} lượt.", name, connection.AutopilotScansLeft);

        try
        {
            // StartScan không trả mã lượt — đọc lại danh sách để ghi bộ lọc của lượt do app bắt đầu.
            var started = (await _zik.GetAutopilotScansAsync(cancellationToken))
                .Where(s => s.Name == name)
                .OrderByDescending(s => s.CreatedAt)
                .FirstOrDefault();
            if (started is not null)
            {
                await UpsertScanAsync(started, startedByApp: true, ZikConnectionAccess.SerializeFilters(filters), cancellationToken);
            }
        }
        catch (Exception ex) when (ex is ZikException or DbUpdateException)
        {
            // Lượt vẫn chạy bên ZIK; lượt đồng bộ sau sẽ thấy và đánh dấu theo tiền tố tên "ManusOps · ".
            _logger.LogWarning("Đã bắt đầu {Name} nhưng chưa đọc lại được danh sách lượt: {Error}", name, ex.GetType().Name);
            _db.ChangeTracker.Entries<ZikScan>().Where(e => e.State is EntityState.Added or EntityState.Modified).ToList().ForEach(e => e.State = EntityState.Detached);
        }

        return name;
    }

    public const string AppScanPrefix = "ManusOps · ";

    private static string ScanName(ZikAutopilotFilters filters, DateTimeOffset now) => $"{AppScanPrefix}{filters.Name} · {now:dd/MM}";

    private async Task PullScanAsync(ZikAutopilotScan scan, ZikScan scanRow, DateTimeOffset now, Tally tally, CancellationToken cancellationToken)
    {
        var start = 0;
        var total = 0;
        for (var page = 0; page < MaxPagesPerScan; page++)
        {
            var result = await _zik.GetAutopilotScanPageAsync(scan.ScanId, start, PageSize, cancellationToken);
            total = result.RecordsTotal;
            tally.Skipped += result.SkippedRows;
            await UpsertAsync(result.Rows.Select(row => TrendingMapper.FromAutopilot(row, scan)).ToList(), now, tally, cancellationToken);
            start += PageSize;
            if (start >= total || result.Rows.Count + result.SkippedRows == 0) break;
        }

        // Đã lấy hết những gì ZIK trả (recordsTotal có thể nhỏ hơn itemFound khi ZIK lọc dòng) → coi lượt này đã đủ.
        scanRow.ItemsPulled = Math.Max(total, scan.ItemFound);
        scanRow.PulledAt = now;
        tally.ScansPulled++;
        await _db.SaveChangesAsync(cancellationToken);
    }

    private async Task<ZikScan> UpsertScanAsync(ZikAutopilotScan scan, bool startedByApp, string? filtersJson, CancellationToken cancellationToken)
    {
        var row = _db.ZikScans.Local.FirstOrDefault(x => x.ZikScanId == scan.ScanId)
            ?? await _db.ZikScans.FirstOrDefaultAsync(x => x.ZikScanId == scan.ScanId, cancellationToken);
        if (row is null)
        {
            row = new ZikScan { Id = Guid.NewGuid(), ZikScanId = scan.ScanId };
            _db.ZikScans.Add(row);
        }

        row.Name = scan.Name.Length <= 200 ? scan.Name : scan.Name[..200];
        row.Supplier = scan.Supplier.Length <= 10 ? scan.Supplier : scan.Supplier[..10];
        row.ItemFound = scan.ItemFound;
        row.ZikCreatedAt = scan.CreatedAt;
        row.StartedByApp |= startedByApp || scan.Name.StartsWith(AppScanPrefix, StringComparison.Ordinal);
        row.FiltersJson ??= filtersJson;
        await _db.SaveChangesAsync(cancellationToken);
        return row;
    }

    private async Task UpsertAsync(List<TrendingItem> seen, DateTimeOffset now, Tally tally, CancellationToken cancellationToken) =>
        await _items.UpsertAsync(seen, now, tally.Upsert, keywordScore: null, cancellationToken);

    private static void ApplyLimits(ZikConnection connection, ZikLimits limits, DateTimeOffset now)
    {
        connection.AutopilotScansLeft = limits.ScansLeft;
        connection.AutopilotScanLimit = limits.Limit;
        connection.LimitsCheckedAt = now;
    }

    private void EnsureConfigured()
    {
        if (!_zik.IsConfigured)
        {
            throw new AppException(409, "Máy chủ chưa có ZIK_EMAIL / ZIK_PASSWORD trong .env.", "zik_not_configured");
        }
    }

    // Store ghi mốc nhường vào đúng dòng ZikConnection đang theo dõi (cùng DbContext) → đọc lại được ngay.
    private static AppException ToAppException(ZikException ex, ZikConnection connection) =>
        ex.IsSessionYield && connection.SessionYieldUntil is { } until
            ? ZikYield.Conflict(until)
            : new(502, $"ZIK: {ex.Message}", $"zik_{ex.Code}");

    private static string Shorten(string message) => message.Length <= 500 ? message : message[..500];

    private sealed class Tally
    {
        public int Skipped;
        public int ScansPulled;
        public TrendingUpsertTally Upsert { get; } = new();
    }
}

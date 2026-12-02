using EbayManager.Api.BackgroundJobs;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Finance;
using EbayManager.Api.Features.Inbox;
using EbayManager.Api.Features.Orders;
using Hangfire;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.EbayAccounts;

/// <summary>Kết quả một lượt "đồng bộ ngay" cho MỘT cửa hàng — số thật từ sàn, lỗi ghi theo từng job, không bịa.</summary>
public class AccountSyncNowResult
{
    public Guid EbayAccountId { get; set; }
    public DateTimeOffset SyncedAt { get; set; }
    /// <summary>Số đơn sàn trả về trong lượt này (mới + cập nhật) và số đơn mới tạo.</summary>
    public int Orders { get; set; }
    public int NewOrders { get; set; }
    public int Payouts { get; set; }
    public int Transactions { get; set; }
    public int Matched { get; set; }
    public bool InboxSynced { get; set; }
    /// <summary>Job nào lỗi: "orders", "finance", "inbox" → thông báo an toàn (không lộ token/URL).</summary>
    public Dictionary<string, string> Errors { get; set; } = new();
}

/// <summary>
/// Kéo đơn hàng + tài chính (+ tin nhắn) cho một cửa hàng ngay lập tức, thay vì chờ cron 5 phút / 1 giờ.
/// Dùng khi vừa kết nối OAuth (chạy nền qua Hangfire) và khi người dùng bấm "Đồng bộ ngay" (chạy inline).
/// Mỗi job có try/catch riêng: tài chính lỗi không làm mất đơn hàng đã kéo.
/// </summary>
public class AccountSyncNowService
{
    private readonly AppDbContext _db;
    private readonly OrderService _orders;
    private readonly FinanceSyncService _finance;
    private readonly InboxService _inbox;
    private readonly ILogger<AccountSyncNowService> _logger;

    public AccountSyncNowService(
        AppDbContext db,
        OrderService orders,
        FinanceSyncService finance,
        InboxService inbox,
        ILogger<AccountSyncNowService> logger)
    {
        _db = db;
        _orders = orders;
        _finance = finance;
        _inbox = inbox;
        _logger = logger;
    }

    public async Task<AccountSyncNowResult> RunAsync(EbayAccount account, bool includeInbox, CancellationToken cancellationToken)
    {
        var result = new AccountSyncNowResult { EbayAccountId = account.Id };

        try
        {
            // Nút "Đồng bộ ngay" / lượt đầu sau OAuth: kéo lại đủ 90 ngày để lấp trường mới và ảnh cho đơn cũ.
            var orders = await _orders.SyncAccountAsync(account, cancellationToken, fullBackfill: true);
            result.Orders = orders.Fetched;
            result.NewOrders = orders.Created;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Sync-now orders failed for account {Id}", account.Id);
            result.Errors["orders"] = "Đồng bộ đơn hàng thất bại.";
            await SyncHealthTracker.MarkFailureAsync(_db, account.Id, OrderService.JobName, "Đồng bộ đơn hàng thất bại. Sẽ thử lại.", cancellationToken);
        }

        try
        {
            var finance = await _finance.SyncAccountAsync(account, cancellationToken);
            result.Payouts = finance.Payouts;
            result.Transactions = finance.Transactions;
            result.Matched = finance.Matched;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Sync-now finance failed for account {Id}", account.Id);
            result.Errors["finance"] = "Đồng bộ tài chính thất bại.";
            await SyncHealthTracker.MarkFailureAsync(_db, account.Id, FinanceSyncService.JobName, "Đồng bộ tài chính thất bại. Sẽ thử lại.", cancellationToken);
        }

        if (includeInbox)
        {
            try
            {
                await _inbox.SyncAccountAsync(account, cancellationToken);
                result.InboxSynced = true;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Sync-now inbox failed for account {Id}", account.Id);
                result.Errors["inbox"] = "Đồng bộ tin nhắn thất bại.";
                await SyncHealthTracker.MarkFailureAsync(_db, account.Id, InboxService.JobName, "Đồng bộ tin nhắn thất bại. Sẽ thử lại.", cancellationToken);
            }
        }

        result.SyncedAt = DateTimeOffset.UtcNow;
        return result;
    }
}

/// <summary>Hangfire job chạy nền ngay sau khi kết nối OAuth: backfill 90 ngày đơn + tài chính + tin nhắn cho cửa hàng mới.</summary>
public class AccountSyncNowJob
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<AccountSyncNowJob> _logger;

    public AccountSyncNowJob(IServiceScopeFactory scopes, ILogger<AccountSyncNowJob> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    [AutomaticRetry(Attempts = 1)]
    public async Task Execute(Guid accountId)
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var account = await db.EbayAccounts.FirstOrDefaultAsync(a => a.Id == accountId);
        if (account is null || account.Status != EbayAccountStatus.Active)
        {
            _logger.LogInformation("Skip initial sync: account {Id} missing or not active", accountId);
            return;
        }

        var service = scope.ServiceProvider.GetRequiredService<AccountSyncNowService>();
        var result = await service.RunAsync(account, includeInbox: true, CancellationToken.None);
        _logger.LogInformation(
            "Initial sync for account {Id}: {Orders} orders ({New} new), {Payouts} payouts, {Transactions} transactions, {Errors} errors",
            accountId, result.Orders, result.NewOrders, result.Payouts, result.Transactions, result.Errors.Count);
    }
}

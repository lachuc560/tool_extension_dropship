using EbayManager.Api.BackgroundJobs;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.EbayAccounts;
using EbayManager.Api.Integrations.Ebay;
using Hangfire;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Finance;

public class FinanceSyncResult
{
    /// <summary>Dòng cũ được xếp lại thành chi phí cửa hàng trong lượt này (tự chữa, không cần SQL tay).</summary>
    public int Reclassified { get; set; }
    public int Payouts { get; set; }
    public int Transactions { get; set; }
    public int Matched { get; set; }
}

/// <summary>
/// Kéo payout + transaction từ eBay Finances API, match từng dòng vào đơn theo eBay order id,
/// và chuyển MarketplaceFeeSource của đơn sang Settled khi có phí thật.
/// Sandbox trả dữ liệu rất nghèo — không bịa gì khi sàn trả rỗng.
/// </summary>
public class FinanceSyncService
{
    public const string JobName = "finance-sync";
    private const int PageSize = 100;

    private readonly AppDbContext _db;
    private readonly IEbaySellClient _ebay;
    private readonly EbayAccountService _accounts;

    public FinanceSyncService(AppDbContext db, IEbaySellClient ebay, EbayAccountService accounts)
    {
        _db = db;
        _ebay = ebay;
        _accounts = accounts;
    }

    public async Task<FinanceSyncResult> SyncAccountAsync(EbayAccount account, CancellationToken cancellationToken)
    {
        var result = new FinanceSyncResult();
        var checkpoint = await _db.SyncCheckpoints
            .FirstOrDefaultAsync(c => c.EbayAccountId == account.Id && c.JobName == JobName, cancellationToken);
        var since = (checkpoint?.CursorTime ?? DateTimeOffset.UtcNow.AddDays(-90)).AddMinutes(-10);
        var token = await _accounts.GetValidAccessTokenAsync(account, cancellationToken);
        DateTimeOffset? newest = checkpoint?.CursorTime;

        string? offset = null;
        do
        {
            var page = await _ebay.GetPayoutsAsync(token, since, offset, PageSize, cancellationToken);
            foreach (var remote in page.Payouts)
            {
                if (string.IsNullOrWhiteSpace(remote.PayoutId))
                {
                    continue;
                }

                await UpsertPayoutAsync(account, remote, cancellationToken);
                result.Payouts++;
            }

            offset = page.NextOffset;
        } while (!string.IsNullOrWhiteSpace(offset));

        offset = null;
        do
        {
            var page = await _ebay.GetTransactionsAsync(token, since, offset, PageSize, cancellationToken);
            foreach (var remote in page.Transactions)
            {
                if (string.IsNullOrWhiteSpace(remote.TransactionId))
                {
                    continue;
                }

                var matched = await UpsertTransactionAsync(account, remote, cancellationToken);
                result.Transactions++;
                if (matched)
                {
                    result.Matched++;
                }

                if (newest is null || remote.TransactionDate > newest)
                {
                    newest = remote.TransactionDate;
                }
            }

            offset = page.NextOffset;
        } while (!string.IsNullOrWhiteSpace(offset));

        // Số dư eBay báo (trọn đời) — nguồn duy nhất cho "Total funds", không suy từ transaction 90 ngày
        var funds = await _ebay.GetSellerFundsSummaryAsync(token, cancellationToken);
        if (funds is not null)
        {
            account.TotalFunds = funds.TotalFunds;
            account.AvailableFunds = funds.AvailableFunds;
            account.ProcessingFunds = funds.ProcessingFunds;
            account.OnHoldFunds = funds.OnHoldFunds;
            account.FundsCurrency = funds.Currency;
            account.FundsSyncedAt = DateTimeOffset.UtcNow;
        }

        var previousCursor = checkpoint?.CursorTime;
        if (checkpoint is null)
        {
            checkpoint = new SyncCheckpoint
            {
                Id = Guid.NewGuid(),
                EbayAccountId = account.Id,
                JobName = JobName
            };
            _db.SyncCheckpoints.Add(checkpoint);
        }

        var syncedAt = DateTimeOffset.UtcNow;
        // Trang rỗng không được kéo cursor lùi 10 phút mỗi lượt; giữ cursor cũ.
        checkpoint.CursorTime = newest ?? previousCursor ?? since;
        // Tự chữa dữ liệu cũ: dòng "Unmatched" từ trước khi có StoreCharge (đồng bộ chỉ kéo giao dịch mới nên không
        // được xếp lại) — không có mã đơn và không thuộc loại gắn với đơn thì chuyển sang chi phí cửa hàng ngay tại đây,
        // để không ai phải chạy SQL tay. Không đụng dòng đã match tay hoặc đã bỏ qua.
        var legacyUnmatched = await _db.SettlementTransactions
            .Where(t => t.EbayAccountId == account.Id
                        && t.MatchStatus == TransactionMatchStatus.Unmatched
                        && (t.ExternalOrderId == null || t.ExternalOrderId == string.Empty))
            .ToListAsync(cancellationToken);
        foreach (var legacy in legacyUnmatched.Where(t => !IsOrderLevelType(t.TransactionType)))
        {
            legacy.MatchStatus = TransactionMatchStatus.StoreCharge;
            result.Reclassified++;
        }

        SyncHealthTracker.MarkSuccess(checkpoint, syncedAt);
        await _db.SaveChangesAsync(cancellationToken);
        return result;
    }

    private async Task UpsertPayoutAsync(EbayAccount account, RemotePayout remote, CancellationToken cancellationToken)
    {
        var existing = _db.Payouts.Local.FirstOrDefault(p => p.EbayAccountId == account.Id && p.ExternalPayoutId == remote.PayoutId)
            ?? await _db.Payouts.FirstOrDefaultAsync(p => p.EbayAccountId == account.Id && p.ExternalPayoutId == remote.PayoutId, cancellationToken);
        if (existing is null)
        {
            existing = new Payout
            {
                Id = Guid.NewGuid(),
                TeamId = account.TeamId,
                EbayAccountId = account.Id,
                ExternalPayoutId = remote.PayoutId
            };
            // Add tường minh trên DbSet — không add qua navigation của parent đang tracked (gotcha EF)
            _db.Payouts.Add(existing);
        }

        existing.Amount = remote.Amount;
        existing.Currency = remote.Currency;
        existing.Status = remote.Status;
        existing.PayoutDate = remote.PayoutDate;
        existing.TransactionCount = remote.TransactionCount;
        existing.SyncedAt = DateTimeOffset.UtcNow;
    }

    private async Task<bool> UpsertTransactionAsync(EbayAccount account, RemoteTransaction remote, CancellationToken cancellationToken)
    {
        var existing = _db.SettlementTransactions.Local.FirstOrDefault(t => t.EbayAccountId == account.Id && t.ExternalTransactionId == remote.TransactionId)
            ?? await _db.SettlementTransactions.FirstOrDefaultAsync(t => t.EbayAccountId == account.Id && t.ExternalTransactionId == remote.TransactionId, cancellationToken);
        if (existing is null)
        {
            existing = new SettlementTransaction
            {
                Id = Guid.NewGuid(),
                TeamId = account.TeamId,
                EbayAccountId = account.Id,
                ExternalTransactionId = remote.TransactionId
            };
            _db.SettlementTransactions.Add(existing);
        }

        existing.ExternalPayoutId = remote.PayoutId;
        existing.ExternalOrderId = remote.OrderId;
        existing.TransactionType = remote.TransactionType;
        existing.Amount = remote.Amount;
        existing.FeeAmount = remote.TotalFeeAmount;
        existing.AdFeeAmount = remote.AdFeeAmount;
        existing.Currency = remote.Currency;
        existing.TransactionDate = remote.TransactionDate;
        existing.Memo = remote.Memo;
        existing.SyncedAt = DateTimeOffset.UtcNow;

        // Match tay của kế toán không bị sync ghi đè
        if (existing.MatchStatus is TransactionMatchStatus.ManualMatched or TransactionMatchStatus.Ignored)
        {
            return existing.MatchStatus == TransactionMatchStatus.ManualMatched;
        }

        if (!string.IsNullOrWhiteSpace(remote.OrderId))
        {
            var order = await _db.EbayOrders
                .FirstOrDefaultAsync(o => o.EbayAccountId == account.Id && o.EbayOrderId == remote.OrderId, cancellationToken);
            if (order is not null)
            {
                existing.OrderId = order.Id;
                existing.MatchStatus = TransactionMatchStatus.Matched;
                await ApplySettledFeeAsync(order.Id, cancellationToken);
                return true;
            }
        }

        existing.OrderId = null;
        // Khoản KHÔNG thuộc loại gắn với đơn và sàn cũng không ghi mã đơn (phí thuê shop hàng tháng, điều chỉnh, trợ giá), hoặc phí
        // quảng cáo của đơn app chưa có: không ghép được → tự phân loại chi phí cửa hàng để báo cáo vẫn tính, không đẩy vào hàng chờ tay.
        // Ngược lại, SALE/REFUND/DISPUTE không ghép được là bất thường thật → vẫn để người kiểm tra.
        var separateAdCharge = remote.AdFeeAmount is not null
            && string.Equals(remote.TransactionType, "NON_SALE_CHARGE", StringComparison.OrdinalIgnoreCase);
        existing.MatchStatus = !IsOrderLevelType(remote.TransactionType) && (string.IsNullOrWhiteSpace(remote.OrderId) || separateAdCharge)
            ? TransactionMatchStatus.StoreCharge
            : TransactionMatchStatus.Unmatched;
        return false;
    }

    /// <summary>Loại giao dịch luôn gắn với một đơn — thiếu mã đơn là bất thường, cần người kiểm tra chứ không tự xếp loại.</summary>
    private static bool IsOrderLevelType(string? transactionType) =>
        transactionType is not null && (
            transactionType.Equals("SALE", StringComparison.OrdinalIgnoreCase) ||
            transactionType.Equals("REFUND", StringComparison.OrdinalIgnoreCase) ||
            transactionType.Equals("DISPUTE", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Phí sàn Settled của đơn = Σ |totalFeeAmount| các transaction SALE đã match vào đơn
    /// + phí quảng cáo eBay thu thành dòng riêng (NON_SALE_CHARGE có AdFeeAmount, đã trừ phần hoàn).
    /// Gộp vào cùng một số để Thực nhận, Lãi lỗ và Phân tích tự trừ phí quảng cáo mà không đổi công thức;
    /// màn đơn tách lại "Phí bán hàng" = phí sàn − phí quảng cáo. Chỉ ghi khi có dòng SALE có phí thật — không suy diễn.
    /// </summary>
    public async Task ApplySettledFeeAsync(Guid orderId, CancellationToken cancellationToken)
    {
        var tracked = _db.SettlementTransactions.Local
            .Where(t => t.OrderId == orderId &&
                        (t.MatchStatus == TransactionMatchStatus.Matched || t.MatchStatus == TransactionMatchStatus.ManualMatched))
            .ToList();
        var stored = await _db.SettlementTransactions
            .Where(t => t.OrderId == orderId &&
                        (t.MatchStatus == TransactionMatchStatus.Matched || t.MatchStatus == TransactionMatchStatus.ManualMatched))
            .ToListAsync(cancellationToken);
        var transactions = stored.Concat(tracked).DistinctBy(t => t.Id).ToList();

        var saleFees = transactions
            .Where(t => string.Equals(t.TransactionType, "SALE", StringComparison.OrdinalIgnoreCase) && t.FeeAmount is not null)
            .Sum(t => Math.Abs(t.FeeAmount!.Value));
        var separateAdFees = transactions
            .Where(t => string.Equals(t.TransactionType, "NON_SALE_CHARGE", StringComparison.OrdinalIgnoreCase) && t.AdFeeAmount is not null)
            .Sum(t => t.AdFeeAmount!.Value);
        var finance = _db.OrderFinances.Local.FirstOrDefault(f => f.OrderId == orderId)
            ?? await _db.OrderFinances.FirstOrDefaultAsync(f => f.OrderId == orderId, cancellationToken);
        if (saleFees <= 0m)
        {
            // Không còn dòng SALE nào match (ví dụ kế toán chuyển dòng sang đơn khác): bỏ trạng thái Settled cũ.
            if (finance is not null && finance.MarketplaceFeeSource == FinanceSource.Settled)
            {
                finance.MarketplaceFee = null;
                finance.MarketplaceFeeSource = FinanceSource.None;
                finance.UpdatedAt = DateTimeOffset.UtcNow;
            }

            return;
        }

        if (finance is null)
        {
            finance = new OrderFinance { Id = Guid.NewGuid(), OrderId = orderId };
            _db.OrderFinances.Add(finance);
        }

        finance.MarketplaceFee = saleFees + separateAdFees;
        finance.MarketplaceFeeSource = FinanceSource.Settled;
        finance.UpdatedAt = DateTimeOffset.UtcNow;
    }
}

/// <summary>Job định kỳ mỗi giờ — payout/settlement thay đổi chậm, không cần */5.</summary>
public class FinanceSyncJob
{
    private readonly AppDbContext _db;
    private readonly FinanceSyncService _finance;
    private readonly ILogger<FinanceSyncJob> _logger;

    public FinanceSyncJob(AppDbContext db, FinanceSyncService finance, ILogger<FinanceSyncJob> logger)
    {
        _db = db;
        _finance = finance;
        _logger = logger;
    }

    [AutomaticRetry(Attempts = 0)]
    public async Task Execute()
    {
        var accounts = await _db.EbayAccounts.Where(a => a.Status == EbayAccountStatus.Active).ToListAsync();
        foreach (var account in accounts)
        {
            try
            {
                await _finance.SyncAccountAsync(account, CancellationToken.None);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Finance sync failed for account {Id}", account.Id);
                account.LastError = "Đồng bộ tài chính thất bại. Sẽ thử lại.";
                await SyncHealthTracker.MarkFailureAsync(
                    _db,
                    account.Id,
                    FinanceSyncService.JobName,
                    "Đồng bộ tài chính thất bại. Sẽ thử lại.");
            }
        }
    }
}

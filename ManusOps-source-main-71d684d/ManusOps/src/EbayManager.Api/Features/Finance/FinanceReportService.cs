using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Finance;

public class SettlementSummaryDto
{
    public decimal PayoutTotal { get; set; }
    public int PayoutCount { get; set; }
    public decimal SettledFeeTotal { get; set; }
    public int SettledOrders { get; set; }
    public int UnmatchedCount { get; set; }
    /// <summary>Khoản eBay thu/trả ở cấp cửa hàng (phí thuê shop, điều chỉnh…) — không thuộc đơn nào, tự phân loại.</summary>
    public decimal StoreChargeTotal { get; set; }
    public int StoreChargeCount { get; set; }
    public string Currency { get; set; } = "USD";
    /// <summary>Các tiền tệ xuất hiện trong kỳ. Khi nhiều hơn một, tổng ở trên chỉ tính cho <see cref="Currency"/>.</summary>
    public List<string> Currencies { get; set; } = [];
    public bool MixedCurrencies { get; set; }
}

public class PayoutDto
{
    public Guid Id { get; set; }
    public Guid EbayAccountId { get; set; }
    public string StoreName { get; set; } = string.Empty;
    public string ExternalPayoutId { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "USD";
    public string Status { get; set; } = string.Empty;
    public DateTimeOffset PayoutDate { get; set; }
    public int TransactionCount { get; set; }
}

public class SettlementTransactionDto
{
    public Guid Id { get; set; }
    public Guid EbayAccountId { get; set; }
    public string StoreName { get; set; } = string.Empty;
    public string ExternalTransactionId { get; set; } = string.Empty;
    public string? ExternalOrderId { get; set; }
    public Guid? OrderId { get; set; }
    public string? OrderEbayId { get; set; }
    public string TransactionType { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public decimal? FeeAmount { get; set; }
    public string Currency { get; set; } = "USD";
    public DateTimeOffset TransactionDate { get; set; }
    public string? Memo { get; set; }
    public string MatchStatus { get; set; } = "Unmatched";
}

public class PnlCoverageDto
{
    public int Orders { get; set; }
    public int WithCogs { get; set; }
    public int WithSettledFee { get; set; }
    public int CogsPct { get; set; }
    public int FeePct { get; set; }
}

public class PnlRowDto
{
    public string Key { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public bool Unassigned { get; set; }
    public int Orders { get; set; }
    public decimal Revenue { get; set; }
    public decimal SettledFees { get; set; }
    public decimal Cogs { get; set; }
    public decimal ShippingCost { get; set; }
    public decimal StoreCharges { get; set; }
    public decimal NetProfit { get; set; }
    public decimal? MarginPct { get; set; }
}

/// <summary>Strip tổng đầu trang PnL (UI-13) — cộng từ rows, biên tính bằng FinanceMath.Margin.</summary>
public class PnlTotalsDto
{
    public int Orders { get; set; }
    public decimal Revenue { get; set; }
    public decimal Cogs { get; set; }
    public decimal SettledFees { get; set; }
    public decimal ShippingCost { get; set; }
    public decimal StoreCharges { get; set; }
    public decimal NetProfit { get; set; }
    public decimal? MarginPct { get; set; }
}

public class PnlReportDto
{
    /// <summary>Tiền tệ của các đơn và phí cửa hàng được tính trong báo cáo; nhiều hơn một nghĩa là tổng đang cộng chéo tiền tệ — UI phải cảnh báo.</summary>
    public List<string> Currencies { get; set; } = [];
    public bool MixedCurrencies { get; set; }
    public PnlCoverageDto Coverage { get; set; } = new();
    public PnlTotalsDto Totals { get; set; } = new();
    public List<PnlRowDto> Rows { get; set; } = [];
}

public class BalanceStoreDto
{
    public Guid EbayAccountId { get; set; }
    public string StoreName { get; set; } = string.Empty;
    public decimal PaidOut { get; set; }
    public decimal Processing { get; set; }
    public decimal HoldAmount { get; set; }
    public int HoldOrders { get; set; }
    public DateTimeOffset? LastPayoutDate { get; set; }
    // Số dư eBay báo (seller_funds_summary) — null khi finance sync chưa chạy
    public decimal? TotalFunds { get; set; }
    public decimal? AvailableFunds { get; set; }
    public decimal? ProcessingFunds { get; set; }
    public decimal? OnHoldFunds { get; set; }
    public string? FundsCurrency { get; set; }
    public DateTimeOffset? FundsSyncedAt { get; set; }
}

public class BalanceReportDto
{
    public List<string> Currencies { get; set; } = [];
    public bool MixedCurrencies { get; set; }
    public decimal PaidOut { get; set; }
    public decimal Processing { get; set; }
    public decimal HoldAmount { get; set; }
    public int HoldOrders { get; set; }
    public List<BalanceStoreDto> Stores { get; set; } = [];
}

public class CogsMissingRowDto
{
    public string Sku { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public Guid? ProductId { get; set; }
    public string? Channel { get; set; }
    public decimal Revenue { get; set; }
    public int Orders { get; set; }
}

public class CogsCoverageDto
{
    public int Orders { get; set; }
    public int WithCogs { get; set; }
    public int Pct { get; set; }
    public List<CogsMissingRowDto> Missing { get; set; } = [];
}

public class MatchTransactionRequest
{
    public Guid OrderId { get; set; }
}

public class FinanceReportService
{
    private readonly AppDbContext _db;
    private readonly FinanceSyncService _sync;

    public FinanceReportService(AppDbContext db, FinanceSyncService sync)
    {
        _db = db;
        _sync = sync;
    }

    public async Task<SettlementSummaryDto> SettlementSummaryAsync(User actor, int days, Guid? shopId, CancellationToken ct)
    {
        AccessRules.EnsureFinanceAccess(actor);
        var from = DateTimeOffset.UtcNow.AddDays(-days);
        var accountIds = await VisibleAccountIdsAsync(actor, shopId, ct);

        var payouts = await _db.Payouts.AsNoTracking()
            .Where(p => accountIds.Contains(p.EbayAccountId) && p.PayoutDate >= from)
            .ToListAsync(ct);
        var settledTx = await _db.SettlementTransactions.AsNoTracking()
            .Where(t => accountIds.Contains(t.EbayAccountId) && t.TransactionDate >= from)
            .ToListAsync(ct);
        var settledOrders = await _db.OrderFinances.AsNoTracking()
            .Where(f => f.MarketplaceFeeSource == FinanceSource.Settled &&
                        accountIds.Contains(f.Order.EbayAccountId) && f.Order.OrderDate >= from)
            .CountAsync(ct);
        var unmatched = await _db.SettlementTransactions.AsNoTracking()
            .Where(t => accountIds.Contains(t.EbayAccountId) && t.MatchStatus == TransactionMatchStatus.Unmatched)
            .CountAsync(ct);

        var currencies = payouts.Select(p => p.Currency).Concat(settledTx.Select(t => t.Currency))
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c.ToUpperInvariant())
            .Distinct()
            .OrderBy(c => c)
            .ToList();
        // Nhiều tiền tệ (store US + GB…): không cộng chéo; tổng chỉ tính cho tiền tệ có nhiều payout nhất và cắm cờ.
        var primary = payouts.GroupBy(p => p.Currency.ToUpperInvariant()).OrderByDescending(g => g.Count()).FirstOrDefault()?.Key
            ?? currencies.FirstOrDefault()
            ?? "USD";
        var storeCharges = settledTx
            .Where(t => t.MatchStatus == TransactionMatchStatus.StoreCharge)
            .Where(t => string.Equals(t.Currency, primary, StringComparison.OrdinalIgnoreCase))
            .ToList();

        return new SettlementSummaryDto
        {
            StoreChargeTotal = storeCharges.Sum(t => t.Amount),
            StoreChargeCount = storeCharges.Count,
            PayoutTotal = payouts.Where(p => string.Equals(p.Currency, primary, StringComparison.OrdinalIgnoreCase)).Sum(p => p.Amount),
            PayoutCount = payouts.Count,
            // Phí đã đối chiếu = phí trên dòng SALE/REFUND + phí quảng cáo eBay thu riêng đã ghép vào đơn (dòng này không có totalFeeAmount).
            SettledFeeTotal = settledTx
                .Where(t => string.Equals(t.Currency, primary, StringComparison.OrdinalIgnoreCase))
                .Where(t => t.MatchStatus is TransactionMatchStatus.Matched or TransactionMatchStatus.ManualMatched)
                .Sum(t => t.FeeAmount is not null ? Math.Abs(t.FeeAmount.Value)
                    : string.Equals(t.TransactionType, "NON_SALE_CHARGE", StringComparison.OrdinalIgnoreCase) ? t.AdFeeAmount ?? 0m : 0m),
            SettledOrders = settledOrders,
            UnmatchedCount = unmatched,
            Currency = primary,
            Currencies = currencies,
            MixedCurrencies = currencies.Count > 1
        };
    }

    public async Task<IReadOnlyList<PayoutDto>> PayoutsAsync(User actor, int days, Guid? shopId, CancellationToken ct)
    {
        AccessRules.EnsureFinanceAccess(actor);
        var from = DateTimeOffset.UtcNow.AddDays(-days);
        var accountIds = await VisibleAccountIdsAsync(actor, shopId, ct);
        var stores = await StoreNamesAsync(accountIds, ct);
        var rows = await _db.Payouts.AsNoTracking()
            .Where(p => accountIds.Contains(p.EbayAccountId) && p.PayoutDate >= from)
            .OrderByDescending(p => p.PayoutDate)
            .Take(200)
            .ToListAsync(ct);
        return rows.Select(p => new PayoutDto
        {
            Id = p.Id,
            EbayAccountId = p.EbayAccountId,
            StoreName = stores.GetValueOrDefault(p.EbayAccountId, "—"),
            ExternalPayoutId = p.ExternalPayoutId,
            Amount = p.Amount,
            Currency = p.Currency,
            Status = p.Status,
            PayoutDate = p.PayoutDate,
            TransactionCount = p.TransactionCount
        }).ToList();
    }

    public async Task<IReadOnlyList<SettlementTransactionDto>> TransactionsAsync(
        User actor, string? matchStatus, Guid? shopId, CancellationToken ct)
    {
        AccessRules.EnsureFinanceAccess(actor);
        var accountIds = await VisibleAccountIdsAsync(actor, shopId, ct);
        var stores = await StoreNamesAsync(accountIds, ct);
        var query = _db.SettlementTransactions.AsNoTracking()
            .Where(t => accountIds.Contains(t.EbayAccountId));
        if (!string.IsNullOrWhiteSpace(matchStatus) && Enum.TryParse<TransactionMatchStatus>(matchStatus, true, out var status))
        {
            query = query.Where(t => t.MatchStatus == status);
        }

        var rows = await query
            .OrderByDescending(t => t.TransactionDate)
            .Take(200)
            .ToListAsync(ct);
        var orderIds = rows.Where(t => t.OrderId is not null).Select(t => t.OrderId!.Value).Distinct().ToList();
        var orders = await _db.EbayOrders.AsNoTracking()
            .Where(o => orderIds.Contains(o.Id))
            .ToDictionaryAsync(o => o.Id, o => o.EbayOrderId, ct);

        return rows.Select(t => new SettlementTransactionDto
        {
            Id = t.Id,
            EbayAccountId = t.EbayAccountId,
            StoreName = stores.GetValueOrDefault(t.EbayAccountId, "—"),
            ExternalTransactionId = t.ExternalTransactionId,
            ExternalOrderId = t.ExternalOrderId,
            OrderId = t.OrderId,
            OrderEbayId = t.OrderId is Guid oid ? orders.GetValueOrDefault(oid) : null,
            TransactionType = t.TransactionType,
            Amount = t.Amount,
            FeeAmount = t.FeeAmount,
            Currency = t.Currency,
            TransactionDate = t.TransactionDate,
            Memo = t.Memo,
            MatchStatus = t.MatchStatus.ToString()
        }).ToList();
    }

    /// <summary>Kế toán match tay một dòng chưa đối chiếu vào đơn — ghi audit, phí đơn chuyển Settled.</summary>
    public async Task<SettlementTransactionDto> MatchAsync(User actor, Guid transactionId, MatchTransactionRequest request, CancellationToken ct)
    {
        AccessRules.EnsureFinanceAccess(actor);
        var accountIds = await VisibleAccountIdsAsync(actor, null, ct);
        var tx = await _db.SettlementTransactions
            .FirstOrDefaultAsync(t => t.Id == transactionId && accountIds.Contains(t.EbayAccountId), ct);
        if (tx is null)
        {
            throw new AppException(404, "Không tìm thấy transaction.", "not_found");
        }

        var order = await _db.EbayOrders.FirstOrDefaultAsync(o => o.Id == request.OrderId, ct);
        if (order is null || order.EbayAccountId != tx.EbayAccountId)
        {
            throw new AppException(400, "Đơn không hợp lệ — phải cùng cửa hàng với transaction.", "validation_error",
                new Dictionary<string, string[]> { ["orderId"] = ["Chọn đơn thuộc cùng cửa hàng."] });
        }

        var previousOrderId = tx.OrderId;
        tx.OrderId = order.Id;
        tx.MatchStatus = TransactionMatchStatus.ManualMatched;
        tx.MatchedByUserId = actor.Id;
        await _sync.ApplySettledFeeAsync(order.Id, ct);
        if (previousOrderId is Guid previous && previous != order.Id)
        {
            // Đơn cũ mất dòng này → tính lại phí Settled của đơn cũ thay vì để phí cũ đứng yên.
            await _sync.ApplySettledFeeAsync(previous, ct);
        }

        _db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = actor.Id,
            Action = "settlement.match",
            EntityType = "EbayOrder",
            EntityId = order.Id.ToString(),
            MetadataJson = System.Text.Json.JsonSerializer.Serialize(new { tx.ExternalTransactionId, tx.Amount, tx.FeeAmount, tx.TransactionType }),
            CreatedAt = DateTimeOffset.UtcNow
        });
        await _db.SaveChangesAsync(ct);
        return (await TransactionsAsync(actor, null, null, ct)).First(t => t.Id == tx.Id);
    }

    /// <summary>Đánh dấu bỏ qua dòng không thuộc đơn nào (phí quảng cáo, shipping label rời…). Có audit.</summary>
    public async Task IgnoreAsync(User actor, Guid transactionId, CancellationToken ct)
    {
        AccessRules.EnsureFinanceAccess(actor);
        var accountIds = await VisibleAccountIdsAsync(actor, null, ct);
        var tx = await _db.SettlementTransactions
            .FirstOrDefaultAsync(t => t.Id == transactionId && accountIds.Contains(t.EbayAccountId), ct);
        if (tx is null)
        {
            throw new AppException(404, "Không tìm thấy transaction.", "not_found");
        }

        if (tx.MatchStatus is TransactionMatchStatus.Matched or TransactionMatchStatus.ManualMatched)
        {
            throw new AppException(409, "Dòng đã đối chiếu vào đơn — không thể bỏ qua.", "conflict");
        }

        tx.MatchStatus = TransactionMatchStatus.Ignored;
        tx.MatchedByUserId = actor.Id;
        _db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = actor.Id,
            Action = "settlement.ignore",
            EntityType = "SettlementTransaction",
            EntityId = tx.Id.ToString(),
            MetadataJson = System.Text.Json.JsonSerializer.Serialize(new { tx.ExternalTransactionId, tx.Amount, tx.TransactionType }),
            CreatedAt = DateTimeOffset.UtcNow
        });
        await _db.SaveChangesAsync(ct);
    }

    /// <summary>Sync chủ động do người dùng bấm — chạy inline cho account trong phạm vi.</summary>
    public async Task<FinanceSyncResult> SyncNowAsync(User actor, CancellationToken ct)
    {
        AccessRules.EnsureFinanceAccess(actor);
        var accountIds = await VisibleAccountIdsAsync(actor, null, ct);
        var accounts = await _db.EbayAccounts
            .Where(a => accountIds.Contains(a.Id) && a.Status == EbayAccountStatus.Active)
            .ToListAsync(ct);
        var total = new FinanceSyncResult();
        foreach (var account in accounts)
        {
            var result = await _sync.SyncAccountAsync(account, ct);
            total.Payouts += result.Payouts;
            total.Transactions += result.Transactions;
            total.Matched += result.Matched;
        }

        return total;
    }

    public async Task<PnlReportDto> PnlAsync(User actor, int days, string groupBy, Guid? shopId, CancellationToken ct)
    {
        AccessRules.EnsureFinanceAccess(actor);
        groupBy = groupBy is "assignee" or "creator" or "channel" ? groupBy : "shop";
        var from = DateTimeOffset.UtcNow.AddDays(-days);
        var accountIds = await VisibleAccountIdsAsync(actor, shopId, ct);
        var stores = await StoreNamesAsync(accountIds, ct);

        var orders = await _db.EbayOrders.AsNoTracking()
            .Include(o => o.Finance)
            .Include(o => o.Lines)
            .Where(o => accountIds.Contains(o.EbayAccountId) && o.OrderDate >= from)
            .Where(FinanceOrderRules.IncludedInReports)
            .ToListAsync(ct);

        // Phí cửa hàng không phân bổ được cho một người → chỉ trừ khi nhóm theo cửa hàng / kênh.
        var byPerson = groupBy is "assignee" or "creator";
        var includeStoreCharges = !byPerson;
        var storeChargeTransactions = includeStoreCharges
            ? await _db.SettlementTransactions.AsNoTracking()
                .Where(t => accountIds.Contains(t.EbayAccountId) && t.TransactionDate >= from &&
                            t.MatchStatus == TransactionMatchStatus.StoreCharge)
                .Select(t => new { t.EbayAccountId, t.Amount, t.Currency })
                .ToListAsync(ct)
            : [];
        var storeChargesByAccount = storeChargeTransactions
            .GroupBy(t => t.EbayAccountId)
            .ToDictionary(group => group.Key, group => group.Sum(t => t.Amount));

        var users = await _db.Users.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.DisplayName, ct);
        var cogsIndex = await FinanceOrderRules.BuildCogsIndexAsync(_db, orders, ct);
        var creators = groupBy == "creator" ? await Analytics.ListingAttribution.BuildAsync(_db, orders, ct) : [];

        var report = new PnlReportDto();
        var groups = new Dictionary<string, (string Label, bool Unassigned, List<(EbayOrder Order, decimal? Cogs)> Items)>();
        foreach (var order in orders)
        {
            var cogs = FinanceOrderRules.ResolveOrderCogs(order, cogsIndex);
            if (cogs is not null)
            {
                report.Coverage.WithCogs++;
            }

            if (order.Finance?.MarketplaceFeeSource == FinanceSource.Settled)
            {
                report.Coverage.WithSettledFee++;
            }

            var (key, label, unassigned) = groupBy switch
            {
                "assignee" => order.AssigneeUserId is Guid uid
                    ? (uid.ToString(), users.GetValueOrDefault(uid, "?"), false)
                    : ("none", "Chưa gán", true),
                "creator" => creators.GetValueOrDefault(order.Id) is Guid creatorId
                    ? (creatorId.ToString(), users.GetValueOrDefault(creatorId, "Người dùng đã xóa"), false)
                    : (Analytics.ListingAttribution.UnknownKey, Analytics.ListingAttribution.UnknownLabel, true),
                "channel" => OrderChannel(order, cogsIndex),
                _ => (order.EbayAccountId.ToString(), stores.GetValueOrDefault(order.EbayAccountId, "—"), false)
            };

            if (!groups.TryGetValue(key, out var group))
            {
                group = (label, unassigned, []);
                groups[key] = group;
            }

            group.Items.Add((order, cogs));
            groups[key] = group;
        }

        report.Coverage.Orders = orders.Count;
        report.Coverage.CogsPct = Pct(report.Coverage.WithCogs, orders.Count);
        report.Coverage.FeePct = Pct(report.Coverage.WithSettledFee, orders.Count);

        foreach (var (key, group) in groups)
        {
            var row = new PnlRowDto { Key = key, Label = group.Label, Unassigned = group.Unassigned, Orders = group.Items.Count };
            foreach (var (order, cogs) in group.Items)
            {
                var revenue = FinanceMath.TotalSellerReceives(order.Finance, order.Total);
                var fee = FinanceMath.SettledMarketplaceFee(order.Finance) ?? 0m;
                var ship = order.Finance?.ShippingCostMarketplace ?? 0m;
                row.Revenue += revenue;
                row.SettledFees += fee;
                row.ShippingCost += ship;
                row.Cogs += cogs ?? 0m;
                row.NetProfit += FinanceMath.NetProfit(order.Finance, order.Total, cogs);
            }

            if (groupBy == "shop" && Guid.TryParse(key, out var accountId))
            {
                row.StoreCharges = storeChargesByAccount.GetValueOrDefault(accountId);
                row.NetProfit += row.StoreCharges;
            }

            row.MarginPct = FinanceMath.Margin(row.NetProfit, row.Revenue);
            report.Rows.Add(row);
        }

        if (groupBy == "shop")
        {
            foreach (var (accountId, amount) in storeChargesByAccount.Where(entry => !groups.ContainsKey(entry.Key.ToString())))
            {
                report.Rows.Add(new PnlRowDto
                {
                    Key = accountId.ToString(),
                    Label = stores.GetValueOrDefault(accountId, "—"),
                    StoreCharges = amount,
                    NetProfit = amount
                });
            }
        }

        report.Rows = report.Rows
            .OrderBy(r => r.Unassigned ? 1 : 0)
            .ThenByDescending(r => r.Revenue)
            .ToList();

        if (groupBy == "channel" && storeChargeTransactions.Count > 0)
        {
            var storeCharges = storeChargeTransactions.Sum(t => t.Amount);
            report.Rows.Add(new PnlRowDto
            {
                Key = "store-charges",
                Label = "Chi phí cửa hàng",
                StoreCharges = storeCharges,
                NetProfit = storeCharges
            });
        }

        var currencies = orders.Select(o => (o.Currency ?? "USD").ToUpperInvariant())
            .Concat(storeChargeTransactions.Select(t => (t.Currency ?? "USD").ToUpperInvariant()))
            .Distinct()
            .OrderBy(c => c)
            .ToList();
        report.Currencies = currencies;
        report.MixedCurrencies = currencies.Count > 1;
        report.Totals = new PnlTotalsDto
        {
            Orders = report.Rows.Sum(r => r.Orders),
            Revenue = report.Rows.Sum(r => r.Revenue),
            Cogs = report.Rows.Sum(r => r.Cogs),
            SettledFees = report.Rows.Sum(r => r.SettledFees),
            ShippingCost = report.Rows.Sum(r => r.ShippingCost),
            StoreCharges = report.Rows.Sum(r => r.StoreCharges),
            NetProfit = report.Rows.Sum(r => r.NetProfit)
        };
        report.Totals.MarginPct = FinanceMath.Margin(report.Totals.NetProfit, report.Totals.Revenue);
        return report;
    }

    public async Task<BalanceReportDto> BalanceAsync(User actor, Guid? shopId, CancellationToken ct)
    {
        AccessRules.EnsureFinanceAccess(actor);
        var accountIds = await VisibleAccountIdsAsync(actor, shopId, ct);
        var stores = await StoreNamesAsync(accountIds, ct);

        var accounts = await _db.EbayAccounts.AsNoTracking()
            .Where(a => accountIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, ct);
        var payouts = await _db.Payouts.AsNoTracking()
            .Where(p => accountIds.Contains(p.EbayAccountId))
            .ToListAsync(ct);
        var holdOrders = await _db.EbayOrders.AsNoTracking()
            .Where(o => accountIds.Contains(o.EbayAccountId) && o.PaymentHoldReason != null &&
                        o.PipelineStatus != OrderPipelineStatus.Completed && o.PipelineStatus != OrderPipelineStatus.Cancelled)
            .ToListAsync(ct);

        var report = new BalanceReportDto();
        foreach (var accountId in accountIds)
        {
            var accountPayouts = payouts.Where(p => p.EbayAccountId == accountId).ToList();
            var holds = holdOrders.Where(o => o.EbayAccountId == accountId).ToList();
            var store = new BalanceStoreDto
            {
                EbayAccountId = accountId,
                StoreName = stores.GetValueOrDefault(accountId, "—"),
                PaidOut = accountPayouts.Where(p => string.Equals(p.Status, "SUCCEEDED", StringComparison.OrdinalIgnoreCase)).Sum(p => p.Amount),
                Processing = accountPayouts.Where(p => !string.Equals(p.Status, "SUCCEEDED", StringComparison.OrdinalIgnoreCase) &&
                                                       !string.Equals(p.Status, "REVERSED", StringComparison.OrdinalIgnoreCase)).Sum(p => p.Amount),
                HoldAmount = holds.Sum(o => o.Total),
                HoldOrders = holds.Count,
                LastPayoutDate = accountPayouts.OrderByDescending(p => p.PayoutDate).FirstOrDefault()?.PayoutDate
            };
            if (accounts.TryGetValue(accountId, out var accountRow))
            {
                store.TotalFunds = accountRow.TotalFunds;
                store.AvailableFunds = accountRow.AvailableFunds;
                store.ProcessingFunds = accountRow.ProcessingFunds;
                store.OnHoldFunds = accountRow.OnHoldFunds;
                store.FundsCurrency = accountRow.FundsCurrency;
                store.FundsSyncedAt = accountRow.FundsSyncedAt;
            }
            report.Stores.Add(store);
            report.PaidOut += store.PaidOut;
            report.Processing += store.Processing;
            report.HoldAmount += store.HoldAmount;
            report.HoldOrders += store.HoldOrders;
        }

        report.Stores = report.Stores.OrderByDescending(s => s.PaidOut).ToList();
        report.Currencies = payouts.Select(p => p.Currency)
            .Concat(accounts.Values.Select(a => a.FundsCurrency ?? string.Empty))
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c.ToUpperInvariant())
            .Distinct()
            .OrderBy(c => c)
            .ToList();
        report.MixedCurrencies = report.Currencies.Count > 1;
        return report;
    }

    public async Task<CogsCoverageDto> CogsCoverageAsync(User actor, int days, Guid? shopId, CancellationToken ct)
    {
        AccessRules.EnsureFinanceAccess(actor);
        var from = DateTimeOffset.UtcNow.AddDays(-days);
        var accountIds = await VisibleAccountIdsAsync(actor, shopId, ct);
        var orders = await _db.EbayOrders.AsNoTracking()
            .Include(o => o.Finance)
            .Include(o => o.Lines)
            .Where(o => accountIds.Contains(o.EbayAccountId) && o.OrderDate >= from)
            // Cùng quy tắc với Lãi lỗ: đơn hoàn toàn bộ không cần giá vốn nên không được tính là "thiếu"
            .Where(FinanceOrderRules.IncludedInReports)
            .ToListAsync(ct);
        var cogsIndex = await FinanceOrderRules.BuildCogsIndexAsync(_db, orders, ct);

        var result = new CogsCoverageDto { Orders = orders.Count };
        var missing = new Dictionary<string, CogsMissingRowDto>(StringComparer.OrdinalIgnoreCase);
        foreach (var order in orders)
        {
            if (FinanceOrderRules.ResolveOrderCogs(order, cogsIndex) is not null)
            {
                result.WithCogs++;
                continue;
            }

            foreach (var line in order.Lines)
            {
                var sku = line.Sku ?? "(không có SKU)";
                if (!string.IsNullOrWhiteSpace(line.Sku) &&
                    cogsIndex.TryGetValue((order.TeamId, line.Sku), out var hit) &&
                    CogsService.ResolveEffective(hit.Entries, order.OrderDate) is not null)
                {
                    continue; // dòng này có giá vốn — đơn thiếu vì dòng khác
                }

                if (!missing.TryGetValue(sku, out var row))
                {
                    var product = string.IsNullOrWhiteSpace(line.Sku)
                        ? null
                        : cogsIndex.TryGetValue((order.TeamId, line.Sku), out var found) ? found.Product : null;
                    row = new CogsMissingRowDto
                    {
                        Sku = sku,
                        Title = line.Title,
                        ProductId = product?.Id,
                        Channel = product?.Channel.ToString()
                    };
                    missing[sku] = row;
                }

                row.Revenue += line.Price * line.Quantity;
                row.Orders++;
            }
        }

        result.Pct = Pct(result.WithCogs, result.Orders);
        result.Missing = missing.Values.OrderByDescending(m => m.Revenue).Take(50).ToList();
        return result;
    }

    // ---- helpers ----

    private static int Pct(int part, int total) => total == 0 ? 0 : (int)Math.Round(part * 100.0 / total);

    private async Task<List<Guid>> VisibleAccountIdsAsync(User actor, Guid? shopId, CancellationToken ct)
    {
        var query = _db.EbayAccounts.AsNoTracking().AsQueryable();
        if (actor.Role != UserRole.SystemAdmin)
        {
            query = actor.TeamId is null ? query.Where(_ => false) : query.Where(a => a.TeamId == actor.TeamId);
        }

        if (shopId is Guid id)
        {
            query = query.Where(a => a.Id == id);
        }

        return await query.Select(a => a.Id).ToListAsync(ct);
    }

    private async Task<Dictionary<Guid, string>> StoreNamesAsync(List<Guid> accountIds, CancellationToken ct) =>
        await _db.EbayAccounts.AsNoTracking()
            .Where(a => accountIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, a => a.StoreName ?? a.Username ?? a.EbayUserId, ct);

    /// <summary>Nhóm sản phẩm của đơn = channel (POD/Dropship) của product khớp SKU dòng đầu tiên khớp được.</summary>
    private static (string Key, string Label, bool Unassigned) OrderChannel(
        EbayOrder order,
        Dictionary<(Guid TeamId, string Sku), (Product Product, List<CogsEntry> Entries)> cogsIndex)
    {
        foreach (var line in order.Lines)
        {
            if (!string.IsNullOrWhiteSpace(line.Sku) && cogsIndex.TryGetValue((order.TeamId, line.Sku), out var hit))
            {
                var channel = hit.Product.Channel.ToString();
                return (channel, channel == "Pod" ? "POD" : "Dropship", false);
            }
        }

        return ("unknown", "Chưa khớp SKU nội bộ", true);
    }
}

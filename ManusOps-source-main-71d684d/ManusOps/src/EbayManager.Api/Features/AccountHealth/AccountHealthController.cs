using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.AccountHealth;

public class AccountHealthBalanceDto
{
    public string Currency { get; set; } = "USD";
    public decimal Amount { get; set; }
}

public class AccountHealthRowDto
{
    public Guid Id { get; set; }
    public Guid TeamId { get; set; }
    public string StoreName { get; set; } = string.Empty;
    public string Status { get; set; } = nameof(EbayAccountStatus.Active);
    public string RiskLevel { get; set; } = "Healthy";
    public List<string> Reasons { get; set; } = [];
    public DateTimeOffset AccessTokenExpiresAt { get; set; }
    public DateTimeOffset? RefreshTokenExpiresAt { get; set; }
    public DateTimeOffset? LastSyncedAt { get; set; }
    public string? LastError { get; set; }
    public decimal? OnHoldFunds { get; set; }
    public string? FundsCurrency { get; set; }
    public DateTimeOffset? FundsSyncedAt { get; set; }
    public int HoldOrders { get; set; }
    public int Orders30Days { get; set; }
}

public class AccountHealthReportDto
{
    public int Total { get; set; }
    public int Healthy { get; set; }
    public int Warning { get; set; }
    public int Critical { get; set; }
    public int TokenExpiring30Days { get; set; }
    public int StaleSync { get; set; }
    public List<AccountHealthBalanceDto> HoldsByCurrency { get; set; } = [];
    public List<AccountHealthRowDto> Accounts { get; set; } = [];
    public DateTimeOffset GeneratedAt { get; set; }
}

[ApiController]
[Route("api/account-health")]
[Authorize]
public class AccountHealthController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly CurrentUserService _currentUser;

    public AccountHealthController(AppDbContext db, CurrentUserService currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    [HttpGet]
    public async Task<ActionResult<AccountHealthReportDto>> Get(CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var since = now.AddDays(-30);
        var staleBefore = now.AddMinutes(-30);

        var accountsQuery = _db.EbayAccounts.AsNoTracking().AsQueryable();
        accountsQuery = actor.Role switch
        {
            UserRole.SystemAdmin => accountsQuery,
            UserRole.TeamAdmin or UserRole.Accountant when actor.TeamId is Guid teamId => accountsQuery.Where(account => account.TeamId == teamId),
            UserRole.Employee => accountsQuery.Where(account => account.Assignments.Any(assignment => assignment.UserId == actor.Id)),
            _ => accountsQuery.Where(_ => false)
        };

        var accounts = await accountsQuery
            .OrderBy(account => account.DisplayName ?? account.StoreName ?? account.Username ?? account.EbayUserId)
            .Select(account => new
            {
                account.Id,
                account.TeamId,
                StoreName = account.DisplayName ?? account.StoreName ?? account.Username ?? account.EbayUserId,
                account.Status,
                account.AccessTokenExpiresAt,
                account.RefreshTokenExpiresAt,
                account.LastSyncedAt,
                account.LastError,
                account.OnHoldFunds,
                account.FundsCurrency,
                account.FundsSyncedAt
            })
            .ToListAsync(cancellationToken);
        var accountIds = accounts.Select(account => account.Id).ToList();

        var orderCounts = await _db.EbayOrders.AsNoTracking()
            .Where(order => accountIds.Contains(order.EbayAccountId) && order.OrderDate >= since)
            .GroupBy(order => order.EbayAccountId)
            .Select(group => new
            {
                AccountId = group.Key,
                Orders30Days = group.Count(),
                HoldOrders = group.Count(order => order.PaymentHoldReason != null && order.PaymentHoldReason != "")
            })
            .ToDictionaryAsync(item => item.AccountId, cancellationToken);

        var rows = accounts.Select(account =>
        {
            var reasons = new List<string>();
            var risk = "Healthy";
            if (account.Status != EbayAccountStatus.Active)
            {
                risk = "Critical";
                reasons.Add("Cửa hàng cần kết nối lại với eBay.");
            }

            if (account.RefreshTokenExpiresAt is DateTimeOffset refreshExpiry)
            {
                if (refreshExpiry <= now.AddDays(7))
                {
                    risk = "Critical";
                    reasons.Add("Kết nối eBay sẽ hết hạn trong 7 ngày.");
                }
                else if (refreshExpiry <= now.AddDays(30))
                {
                    if (risk == "Healthy") risk = "Warning";
                    reasons.Add("Kết nối eBay sẽ hết hạn trong 30 ngày.");
                }
            }
            else
            {
                if (risk == "Healthy") risk = "Warning";
                reasons.Add("Chưa ghi nhận hạn kết nối eBay.");
            }

            if (!string.IsNullOrWhiteSpace(account.LastError))
            {
                if (risk == "Healthy") risk = "Warning";
                reasons.Add("Lần đồng bộ gần nhất có lỗi.");
            }

            if (account.LastSyncedAt is null || account.LastSyncedAt < staleBefore)
            {
                if (risk == "Healthy") risk = "Warning";
                reasons.Add("Dữ liệu chưa đồng bộ trong 30 phút gần đây.");
            }

            if (account.OnHoldFunds is > 0)
            {
                if (risk == "Healthy") risk = "Warning";
                reasons.Add("eBay đang giữ một phần số dư.");
            }

            orderCounts.TryGetValue(account.Id, out var counts);
            return new AccountHealthRowDto
            {
                Id = account.Id,
                TeamId = account.TeamId,
                StoreName = account.StoreName,
                Status = account.Status.ToString(),
                RiskLevel = risk,
                Reasons = reasons,
                AccessTokenExpiresAt = account.AccessTokenExpiresAt,
                RefreshTokenExpiresAt = account.RefreshTokenExpiresAt,
                LastSyncedAt = account.LastSyncedAt,
                LastError = account.LastError,
                // Số dư/tiền giữ là dữ liệu tài chính — Nhân viên không được xem.
                OnHoldFunds = actor.Role == UserRole.Employee ? null : account.OnHoldFunds,
                FundsCurrency = actor.Role == UserRole.Employee ? null : account.FundsCurrency,
                FundsSyncedAt = actor.Role == UserRole.Employee ? null : account.FundsSyncedAt,
                HoldOrders = counts?.HoldOrders ?? 0,
                Orders30Days = counts?.Orders30Days ?? 0
            };
        }).ToList();

        return Ok(new AccountHealthReportDto
        {
            Total = rows.Count,
            Healthy = rows.Count(row => row.RiskLevel == "Healthy"),
            Warning = rows.Count(row => row.RiskLevel == "Warning"),
            Critical = rows.Count(row => row.RiskLevel == "Critical"),
            TokenExpiring30Days = rows.Count(row => row.RefreshTokenExpiresAt is DateTimeOffset expiry && expiry <= now.AddDays(30)),
            StaleSync = rows.Count(row => row.LastSyncedAt is null || row.LastSyncedAt < staleBefore),
            HoldsByCurrency = rows
                .Where(row => row.OnHoldFunds is > 0 && !string.IsNullOrWhiteSpace(row.FundsCurrency))
                .GroupBy(row => row.FundsCurrency!.ToUpperInvariant())
                .Select(group => new AccountHealthBalanceDto { Currency = group.Key, Amount = group.Sum(row => row.OnHoldFunds ?? 0) })
                .OrderBy(item => item.Currency)
                .ToList(),
            Accounts = rows,
            GeneratedAt = now
        });
    }
}

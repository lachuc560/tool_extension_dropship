using EbayManager.Api.Common.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EbayManager.Api.Features.Finance;

[ApiController]
[Route("api/finance")]
[Authorize]
public class FinanceController : ControllerBase
{
    private readonly FinanceReportService _reports;
    private readonly CurrentUserService _currentUser;

    public FinanceController(FinanceReportService reports, CurrentUserService currentUser)
    {
        _reports = reports;
        _currentUser = currentUser;
    }

    [HttpGet("settlement-summary")]
    public async Task<ActionResult<SettlementSummaryDto>> SettlementSummary(
        [FromQuery] int days = 30, [FromQuery] Guid? shopId = null, CancellationToken cancellationToken = default)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _reports.SettlementSummaryAsync(actor, Clamp(days), shopId, cancellationToken));
    }

    [HttpGet("payouts")]
    public async Task<ActionResult<IReadOnlyList<PayoutDto>>> Payouts(
        [FromQuery] int days = 90, [FromQuery] Guid? shopId = null, CancellationToken cancellationToken = default)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _reports.PayoutsAsync(actor, Clamp(days), shopId, cancellationToken));
    }

    [HttpGet("transactions")]
    public async Task<ActionResult<IReadOnlyList<SettlementTransactionDto>>> Transactions(
        [FromQuery] string? matchStatus = null, [FromQuery] Guid? shopId = null, CancellationToken cancellationToken = default)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _reports.TransactionsAsync(actor, matchStatus, shopId, cancellationToken));
    }

    [HttpPost("transactions/{id:guid}/match")]
    public async Task<ActionResult<SettlementTransactionDto>> Match(
        Guid id, [FromBody] MatchTransactionRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _reports.MatchAsync(actor, id, request, cancellationToken));
    }

    [HttpPost("transactions/{id:guid}/ignore")]
    public async Task<IActionResult> Ignore(Guid id, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        await _reports.IgnoreAsync(actor, id, cancellationToken);
        return NoContent();
    }

    /// <summary>Đồng bộ settlement chủ động (người dùng bấm) — chạy inline, trả kết quả thật.</summary>
    [HttpPost("sync")]
    public async Task<ActionResult<FinanceSyncResult>> Sync(CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _reports.SyncNowAsync(actor, cancellationToken));
    }

    [HttpGet("pnl")]
    public async Task<ActionResult<PnlReportDto>> Pnl(
        [FromQuery] int days = 30, [FromQuery] string groupBy = "shop", [FromQuery] Guid? shopId = null,
        CancellationToken cancellationToken = default)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _reports.PnlAsync(actor, Clamp(days), groupBy, shopId, cancellationToken));
    }

    [HttpGet("balance")]
    public async Task<ActionResult<BalanceReportDto>> Balance(
        [FromQuery] Guid? shopId = null, CancellationToken cancellationToken = default)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _reports.BalanceAsync(actor, shopId, cancellationToken));
    }

    [HttpGet("cogs-coverage")]
    public async Task<ActionResult<CogsCoverageDto>> CogsCoverage(
        [FromQuery] int days = 30, [FromQuery] Guid? shopId = null, CancellationToken cancellationToken = default)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _reports.CogsCoverageAsync(actor, Clamp(days), shopId, cancellationToken));
    }

    private static int Clamp(int days) => Math.Clamp(days, 1, 365);
}

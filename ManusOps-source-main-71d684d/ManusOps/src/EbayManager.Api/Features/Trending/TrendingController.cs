using EbayManager.Api.Common.Authorization;
using Hangfire;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EbayManager.Api.Features.Trending;

[ApiController]
[Authorize(Roles = "SystemAdmin")]
[Route("api/trending")]
public class TrendingController : ControllerBase
{
    private readonly TrendingQueryService _query;
    private readonly ZikService _zik;
    private readonly CurrentUserService _currentUser;
    private readonly IBackgroundJobClient _jobs;

    public TrendingController(TrendingQueryService query, ZikService zik, CurrentUserService currentUser, IBackgroundJobClient jobs)
    {
        _query = query;
        _zik = zik;
        _currentUser = currentUser;
        _jobs = jobs;
    }

    [HttpGet]
    public async Task<ActionResult<TrendingPageDto>> List(
        [FromQuery] string? supplier, [FromQuery] string? status, [FromQuery] string? origin, [FromQuery] string? search,
        [FromQuery] int? minSales, [FromQuery] decimal? minProfit, [FromQuery] decimal? minRoi,
        [FromQuery] decimal? minPrice, [FromQuery] decimal? maxPrice, [FromQuery] string? sort, [FromQuery] string? dir,
        CancellationToken cancellationToken, [FromQuery] int page = 1, [FromQuery] int pageSize = 50,
        [FromQuery] Guid? keywordId = null, [FromQuery] int? minScore = null, [FromQuery] bool? rising = null, [FromQuery] string? seller = null)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        TrendingQueryService.EnsureCanView(actor);
        return Ok(await _query.ListAsync(
            new TrendingQuery(supplier, status, origin, search, minSales, minProfit, minRoi, minPrice, maxPrice, sort, dir, page, pageSize, keywordId, minScore, rising, seller),
            cancellationToken));
    }

    [HttpPatch("{id:guid}")]
    public async Task<ActionResult<TrendingItemDto>> UpdateStatus(Guid id, [FromBody] UpdateTrendingStatusRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        TrendingQueryService.EnsureCanView(actor);
        return Ok(await _query.UpdateStatusAsync(actor, id, request?.Status, cancellationToken));
    }

    [HttpPost("status")]
    public async Task<ActionResult<BulkTrendingStatusResult>> BulkStatus([FromBody] BulkTrendingStatusRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        TrendingQueryService.EnsureCanView(actor);
        return Ok(await _query.BulkUpdateStatusAsync(actor, request ?? new BulkTrendingStatusRequest(null, null), cancellationToken));
    }

    [HttpGet("zik")]
    public async Task<ActionResult<ZikStatusDto>> Status(CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        TrendingQueryService.EnsureCanView(actor);
        return Ok(await _query.GetStatusAsync(actor, cancellationToken));
    }

    [HttpPost("zik/sync")]
    public async Task<ActionResult<object>> Sync(CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        TrendingQueryService.EnsureCanManage(actor);
        if (!await _query.MarkSyncRequestedAsync(cancellationToken))
        {
            return StatusCode(StatusCodes.Status429TooManyRequests, new { message = "Vừa yêu cầu đồng bộ — đợi 2 phút rồi bấm lại.", code = "zik_sync_recent" });
        }

        _jobs.Enqueue<ZikSyncJob>(job => job.Execute());
        return Accepted(new { queued = true });
    }

    [HttpPost("zik/scan")]
    public async Task<ActionResult<ZikScanStarted>> Scan(CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        TrendingQueryService.EnsureCanManage(actor);
        return Ok(await _zik.StartManualScanAsync(actor, cancellationToken));
    }

    [HttpPut("zik/settings")]
    public async Task<ActionResult<ZikSettingsDto>> Settings([FromBody] ZikSettingsDto request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        TrendingQueryService.EnsureSystemAdmin(actor);
        return Ok(await _query.UpdateSettingsAsync(actor, request, cancellationToken));
    }

    [HttpPost("zik/reconnect")]
    public async Task<ActionResult<object>> Reconnect(CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        TrendingQueryService.EnsureSystemAdmin(actor);
        await _zik.ReconnectAsync(actor, cancellationToken);
        _zik.ScheduleSync(TimeSpan.FromSeconds(5));
        return Ok(new { connected = true });
    }
}

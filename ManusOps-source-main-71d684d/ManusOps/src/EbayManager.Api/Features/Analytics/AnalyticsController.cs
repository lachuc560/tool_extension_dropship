using EbayManager.Api.Common.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EbayManager.Api.Features.Analytics;

[ApiController]
[Route("api/analytics")]
[Authorize]
public class AnalyticsController : ControllerBase
{
    private readonly AnalyticsService _analytics;
    private readonly CurrentUserService _currentUser;

    public AnalyticsController(AnalyticsService analytics, CurrentUserService currentUser)
    {
        _analytics = analytics;
        _currentUser = currentUser;
    }

    [HttpGet("overview")]
    public async Task<ActionResult<AnalyticsOverviewDto>> Overview(
        [FromQuery] int days = 30,
        [FromQuery] Guid? shopId = null,
        CancellationToken cancellationToken = default)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _analytics.OverviewAsync(actor, NormalizeDays(days), shopId, cancellationToken));
    }

    [HttpGet("top-products")]
    public async Task<ActionResult<AnalyticsTopProductsDto>> TopProducts(
        [FromQuery] int days = 30,
        [FromQuery] Guid? shopId = null,
        CancellationToken cancellationToken = default)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _analytics.TopProductsAsync(actor, NormalizeDays(days), shopId, cancellationToken));
    }

    [HttpGet("regions")]
    public async Task<ActionResult<AnalyticsRegionsDto>> Regions(
        [FromQuery] int days = 30,
        [FromQuery] Guid? shopId = null,
        CancellationToken cancellationToken = default)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _analytics.RegionsAsync(actor, NormalizeDays(days), shopId, cancellationToken));
    }

    private static int NormalizeDays(int days) => days is 7 or 30 or 90 ? days : 30;
}

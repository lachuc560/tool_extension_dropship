using EbayManager.Api.Common.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EbayManager.Api.Features.AlertRules;

[ApiController]
[Route("api/alerts")]
[Authorize]
public class InAppAlertsController : ControllerBase
{
    private readonly InAppAlertService _alerts;
    private readonly CurrentUserService _currentUser;

    public InAppAlertsController(InAppAlertService alerts, CurrentUserService currentUser)
    {
        _alerts = alerts;
        _currentUser = currentUser;
    }

    [HttpGet]
    public async Task<ActionResult<InAppAlertListDto>> List(
        [FromQuery] bool unreadOnly = false,
        [FromQuery] int take = 20,
        CancellationToken cancellationToken = default)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _alerts.ListAsync(actor, unreadOnly, take, cancellationToken));
    }

    [HttpPut("{id:guid}/read")]
    public async Task<IActionResult> MarkRead(Guid id, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        await _alerts.MarkReadAsync(actor, id, cancellationToken);
        return NoContent();
    }

    [HttpPut("read-all")]
    public async Task<ActionResult<object>> MarkAllRead(CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        var count = await _alerts.MarkAllReadAsync(actor, cancellationToken);
        return Ok(new { count });
    }
}

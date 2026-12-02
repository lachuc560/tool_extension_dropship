using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EbayManager.Api.Features.AlertRules;

[ApiController]
[Route("api/alert-rules")]
[Authorize(Roles = $"{nameof(UserRole.SystemAdmin)},{nameof(UserRole.TeamAdmin)}")]
public class AlertRulesController : ControllerBase
{
    private readonly AlertRuleService _rules;
    private readonly AlertEvaluationService _evaluation;
    private readonly CurrentUserService _currentUser;

    public AlertRulesController(
        AlertRuleService rules,
        AlertEvaluationService evaluation,
        CurrentUserService currentUser)
    {
        _rules = rules;
        _evaluation = evaluation;
        _currentUser = currentUser;
    }

    [HttpGet("deliveries")]
    public async Task<ActionResult<IReadOnlyList<AlertDeliveryDto>>> Deliveries(
        [FromQuery] Guid? teamId,
        [FromQuery] int take = 50,
        CancellationToken cancellationToken = default)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _evaluation.ListAsync(actor, teamId, take, cancellationToken));
    }

    [HttpPost("evaluate")]
    public async Task<ActionResult<AlertEvaluationResultDto>> Evaluate(
        [FromQuery] Guid? teamId,
        CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        var effectiveTeamId = actor.Role == UserRole.SystemAdmin ? teamId : actor.TeamId;
        if (effectiveTeamId is not Guid scopedTeamId)
        {
            return BadRequest(new { message = "Chọn team trước khi quét cảnh báo." });
        }

        AlertEvaluationService.EnsureTeamAccess(actor, scopedTeamId);
        return Ok(await _evaluation.EvaluateAsync(scopedTeamId, cancellationToken));
    }

    [HttpGet("options")]
    public ActionResult<AlertRuleOptionsDto> Options() => Ok(_rules.Options());

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<AlertRuleDto>>> List(
        [FromQuery] Guid? teamId,
        CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _rules.ListAsync(actor, teamId, cancellationToken));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<AlertRuleDto>> Get(Guid id, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _rules.GetAsync(actor, id, cancellationToken));
    }

    [HttpPost]
    public async Task<ActionResult<AlertRuleDto>> Create(
        [FromBody] SaveAlertRuleRequest request,
        CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        var result = await _rules.CreateAsync(actor, request, cancellationToken);
        return CreatedAtAction(nameof(Get), new { id = result.Id }, result);
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<AlertRuleDto>> Update(
        Guid id,
        [FromBody] SaveAlertRuleRequest request,
        CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _rules.UpdateAsync(actor, id, request, cancellationToken));
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        await _rules.DeleteAsync(actor, id, cancellationToken);
        return NoContent();
    }
}

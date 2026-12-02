using EbayManager.Api.Common.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EbayManager.Api.Features.AiStudio;

[ApiController]
[Route("api/ai-studio")]
[Authorize]
public class AiStudioController : ControllerBase
{
    private readonly AiStudioService _studio;
    private readonly AiStudioBatchService _batches;
    private readonly CurrentUserService _currentUser;

    public AiStudioController(AiStudioService studio, AiStudioBatchService batches, CurrentUserService currentUser)
    {
        _studio = studio;
        _batches = batches;
        _currentUser = currentUser;
    }

    [HttpPost("batches")]
    public async Task<ActionResult<AiBatchDto>> StartBatch([FromBody] StartAiBatchRequest request, CancellationToken cancellationToken) =>
        Ok(await _batches.StartAsync(await _currentUser.GetRequiredAsync(cancellationToken), request, cancellationToken));

    [HttpGet("batches/latest")]
    public async Task<ActionResult<AiBatchDto?>> LatestBatch(CancellationToken cancellationToken) =>
        Ok(await _batches.LatestAsync(await _currentUser.GetRequiredAsync(cancellationToken), cancellationToken));

    [HttpGet("batches/{id:guid}")]
    public async Task<ActionResult<AiBatchDto>> Batch(Guid id, CancellationToken cancellationToken) =>
        Ok(await _batches.GetAsync(await _currentUser.GetRequiredAsync(cancellationToken), id, cancellationToken));

    [HttpPost("batches/{id:guid}/cancel")]
    public async Task<ActionResult<AiBatchDto>> CancelBatch(Guid id, CancellationToken cancellationToken) =>
        Ok(await _batches.CancelAsync(await _currentUser.GetRequiredAsync(cancellationToken), id, cancellationToken));

    [HttpPost("apply-bulk")]
    public async Task<ActionResult<BulkApplyResult>> ApplyBulk([FromBody] BulkApplyRequest request, CancellationToken cancellationToken) =>
        Ok(await _batches.ApplyAsync(await _currentUser.GetRequiredAsync(cancellationToken), request, cancellationToken));

    [HttpGet("products")]
    public async Task<ActionResult<AiStudioProductPageDto>> List([FromQuery] string? search, [FromQuery] string? filter, [FromQuery] int page = 1, CancellationToken cancellationToken = default) =>
        Ok(await _studio.ListAsync(await _currentUser.GetRequiredAsync(cancellationToken), search, filter, page, cancellationToken));

    [HttpGet("products/{id:guid}")]
    public async Task<ActionResult<AiStudioProductDto>> Get(Guid id, CancellationToken cancellationToken) =>
        Ok(await _studio.GetAsync(await _currentUser.GetRequiredAsync(cancellationToken), id, cancellationToken));

    [HttpPost("products/{id:guid}/titles")]
    public async Task<ActionResult<AiTitlesDto>> Titles(Guid id, CancellationToken cancellationToken) =>
        Ok(await _studio.SuggestTitlesAsync(await _currentUser.GetRequiredAsync(cancellationToken), id, cancellationToken));

    [HttpPost("products/{id:guid}/description")]
    public async Task<ActionResult<AiDescriptionDraftDto>> Description(Guid id, CancellationToken cancellationToken) =>
        Ok(await _studio.SuggestDescriptionAsync(await _currentUser.GetRequiredAsync(cancellationToken), id, cancellationToken));

    [HttpPost("products/{id:guid}/apply")]
    public async Task<ActionResult<AiStudioProductDto>> Apply(Guid id, [FromBody] AiStudioApplyRequest request, CancellationToken cancellationToken) =>
        Ok(await _studio.ApplyAsync(await _currentUser.GetRequiredAsync(cancellationToken), id, request, cancellationToken));

    [HttpGet("settings")]
    public async Task<ActionResult<AiStudioSettingsDto>> Settings(CancellationToken cancellationToken) =>
        Ok(await _studio.GetSettingsAsync(await _currentUser.GetRequiredAsync(cancellationToken), cancellationToken));

    [HttpPut("settings/keys/{provider}")]
    public async Task<ActionResult<SaveAiKeyResultDto>> SaveKey(string provider, [FromBody] SaveAiKeyRequest request, CancellationToken cancellationToken) =>
        Ok(await _studio.SaveKeyAsync(await _currentUser.GetRequiredAsync(cancellationToken), provider, request, cancellationToken));

    [HttpDelete("settings/keys/{provider}")]
    public async Task<ActionResult<AiStudioSettingsDto>> RemoveKey(string provider, CancellationToken cancellationToken) =>
        Ok(await _studio.RemoveKeyAsync(await _currentUser.GetRequiredAsync(cancellationToken), provider, cancellationToken));

    [HttpPut("settings")]
    public async Task<ActionResult<AiStudioSettingsDto>> UpdateSettings([FromBody] UpdateAiStudioSettingsRequest request, CancellationToken cancellationToken) =>
        Ok(await _studio.UpdateSettingsAsync(await _currentUser.GetRequiredAsync(cancellationToken), request, cancellationToken));
}

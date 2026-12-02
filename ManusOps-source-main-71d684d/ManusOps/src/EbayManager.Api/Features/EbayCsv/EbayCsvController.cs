using System.Text.Json;
using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Features.ApiKeys;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace EbayManager.Api.Features.EbayCsv;

[ApiController]
[Route("api/ebay-csv")]
[Authorize]
public class EbayCsvController : ControllerBase
{
    private readonly EbayCsvService _csv;
    private readonly EbayCsvAiService _ai;
    private readonly CurrentUserService _currentUser;
    private readonly ApiKeyService _apiKeys;

    public EbayCsvController(EbayCsvService csv, EbayCsvAiService ai, CurrentUserService currentUser, ApiKeyService apiKeys)
    {
        _csv = csv;
        _ai = ai;
        _currentUser = currentUser;
        _apiKeys = apiKeys;
    }

    /// <summary>Extension gửi sản phẩm seller vừa crawl từ tab đang mở; team lấy từ API key, không nhận từ request.</summary>
    [HttpPost("extension/import")]
    [AllowAnonymous]
    [EnableRateLimiting("import")]
    [RequestSizeLimit(EbayCsvService.MaxExtensionBodyBytes)]
    public async Task<ActionResult<EbayCsvImportResult>> ExtensionImport(
        [FromBody] EbayCsvImportRequest request,
        [FromHeader(Name = "X-Api-Key")] string? apiKey,
        CancellationToken cancellationToken)
    {
        var auth = await _apiKeys.AuthenticateAsync(apiKey, cancellationToken);
        request.TeamId = auth.Key.TeamId;
        request.SiteErrors = [];
        return Ok(await _csv.ImportAsync(auth.User, request, cancellationToken, auth.User.Id));
    }

    [HttpGet("owners")]
    public async Task<ActionResult<IReadOnlyList<EbayCsvOwnerDto>>> Owners([FromQuery] Guid? teamId, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _csv.OwnersAsync(actor, teamId, cancellationToken));
    }

    [HttpGet("workspace")]
    public async Task<ActionResult<EbayCsvWorkspaceDto>> Workspace([FromQuery] Guid? teamId, CancellationToken cancellationToken, [FromQuery] Guid? ownerUserId = null)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _csv.GetWorkspaceAsync(actor, teamId, cancellationToken, ownerUserId));
    }

    /// <summary>Trả nguyên văn DataJson đã lưu (không phân tích lại) vì cả lô có thể tới hàng chục MB.</summary>
    [HttpGet("products")]
    public async Task<ContentResult> Products([FromQuery] Guid? teamId, CancellationToken cancellationToken, [FromQuery] Guid? ownerUserId = null)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Content(await _csv.ListProductsJsonAsync(actor, teamId, cancellationToken, ownerUserId), "application/json; charset=utf-8");
    }

    [HttpPost("products/import")]
    [RequestSizeLimit(EbayCsvService.MaxImportBodyBytes)]
    public async Task<ActionResult<EbayCsvImportResult>> Import([FromBody] EbayCsvImportRequest request, CancellationToken cancellationToken, [FromQuery] Guid? ownerUserId = null)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _csv.ImportAsync(actor, request, cancellationToken, ownerUserId));
    }

    [HttpPost("products/edits")]
    [RequestSizeLimit(EbayCsvService.MaxImportBodyBytes)]
    public async Task<ActionResult<EbayCsvEditsResult>> Edits([FromBody] EbayCsvEditsRequest request, CancellationToken cancellationToken, [FromQuery] Guid? ownerUserId = null)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _csv.SaveEditsAsync(actor, request, cancellationToken, ownerUserId));
    }

    [HttpDelete("products")]
    public async Task<IActionResult> Clear([FromQuery] Guid? teamId, CancellationToken cancellationToken, [FromQuery] Guid? ownerUserId = null)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        await _csv.ClearProductsAsync(actor, teamId, cancellationToken, ownerUserId);
        return NoContent();
    }

    [HttpPut("config")]
    public async Task<ActionResult<object>> Config([FromBody] EbayCsvConfigRequest request, CancellationToken cancellationToken, [FromQuery] Guid? ownerUserId = null)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(new { version = await _csv.SaveConfigAsync(actor, request, cancellationToken, ownerUserId) });
    }

    [HttpPut("catalog")]
    [RequestSizeLimit(EbayCsvService.MaxCatalogBytes + 4096)]
    public async Task<ActionResult<object>> Catalog([FromBody] EbayCsvCatalogRequest request, CancellationToken cancellationToken, [FromQuery] Guid? ownerUserId = null)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(new { version = await _csv.SaveCatalogAsync(actor, request, cancellationToken, ownerUserId) });
    }

    [HttpPost("products/{externalId}/ai")]
    public async Task<ActionResult<JsonElement>> Ai(string externalId, [FromQuery] Guid? teamId, CancellationToken cancellationToken, [FromQuery] Guid? ownerUserId = null)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _ai.SuggestAsync(actor, teamId, externalId, cancellationToken, ownerUserId));
    }
}

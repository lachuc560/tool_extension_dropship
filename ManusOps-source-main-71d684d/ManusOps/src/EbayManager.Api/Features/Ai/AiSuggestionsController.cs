using EbayManager.Api.Common.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EbayManager.Api.Features.Ai;

[ApiController]
[Route("api/products/{id:guid}/ai")]
[Authorize]
public class AiSuggestionsController : ControllerBase
{
    private readonly AiSuggestionService _ai;
    private readonly CurrentUserService _currentUser;

    public AiSuggestionsController(AiSuggestionService ai, CurrentUserService currentUser)
    {
        _ai = ai;
        _currentUser = currentUser;
    }

    [HttpPost("description")]
    public async Task<ActionResult<DescriptionSuggestionDto>> Description(Guid id, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _ai.SuggestDescriptionAsync(actor, id, cancellationToken));
    }

    [HttpPost("seo")]
    public async Task<ActionResult<SeoSuggestionDto>> Seo(Guid id, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _ai.SuggestSeoAsync(actor, id, cancellationToken));
    }

    [HttpPost("aspects")]
    public async Task<ActionResult<AspectSuggestionDto>> Aspects(
        Guid id,
        [FromBody] AspectSuggestionRequest request,
        CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _ai.SuggestAspectsAsync(actor, id, request, cancellationToken));
    }
}

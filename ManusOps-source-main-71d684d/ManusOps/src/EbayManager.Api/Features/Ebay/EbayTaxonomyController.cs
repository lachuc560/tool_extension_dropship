using EbayManager.Api.Common.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EbayManager.Api.Features.Ebay;

[ApiController]
[Route("api/ebay")]
[Authorize]
public class EbayTaxonomyController(EbayTaxonomyService taxonomy, CurrentUserService currentUser) : ControllerBase
{
    [HttpGet("category-aspects")]
    public async Task<ActionResult<CategoryAspectsDto>> Aspects([FromQuery] string? marketplaceId,
        [FromQuery] string? categoryId, [FromQuery] bool refresh, CancellationToken ct)
    {
        // Taxonomy chỉ đọc metadata; kế toán vẫn cần xem nên không dùng EnsureCanOperate.
        var actor = await currentUser.GetRequiredAsync(ct);
        return Ok(await taxonomy.GetAspectsAsync(actor, marketplaceId, categoryId, ct, refresh));
    }

    [HttpGet("category-suggestions")]
    public async Task<ActionResult<CategorySuggestionsDto>> Suggestions([FromQuery] string? marketplaceId,
        [FromQuery] string? q, CancellationToken ct)
    {
        var actor = await currentUser.GetRequiredAsync(ct);
        return Ok(await taxonomy.SuggestCategoriesAsync(actor, marketplaceId, q, ct));
    }
}

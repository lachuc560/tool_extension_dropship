using EbayManager.Api.Common.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EbayManager.Api.Features.ListingTemplates;

[ApiController]
[Route("api/listing-templates")]
[Authorize]
public class ListingTemplatesController : ControllerBase
{
    private readonly ListingTemplateService _templates;
    private readonly CurrentUserService _currentUser;

    public ListingTemplatesController(ListingTemplateService templates, CurrentUserService currentUser)
    {
        _templates = templates;
        _currentUser = currentUser;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ListingTemplateDto>>> List(
        [FromQuery] string? channel,
        [FromQuery] string? podKind,
        [FromQuery] bool includeInactive,
        CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _templates.ListAsync(actor, channel, podKind, includeInactive, cancellationToken));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ListingTemplateDto>> Get(Guid id, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _templates.GetAsync(actor, id, cancellationToken));
    }

    [HttpPost]
    public async Task<ActionResult<ListingTemplateDto>> Create([FromBody] SaveListingTemplateRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _templates.CreateAsync(actor, request, cancellationToken));
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<ListingTemplateDto>> Save(Guid id, [FromBody] SaveListingTemplateRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _templates.SaveAsync(actor, id, request, cancellationToken));
    }
}

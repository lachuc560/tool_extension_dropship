using EbayManager.Api.Common.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EbayManager.Api.Features.Listings;

[ApiController]
[Route("api/listings")]
[Authorize]
public class ListingsController : ControllerBase
{
    private readonly ListingService _listings;
    private readonly CurrentUserService _currentUser;

    public ListingsController(ListingService listings, CurrentUserService currentUser)
    {
        _listings = listings;
        _currentUser = currentUser;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ListingDto>>> List(
        [FromQuery] string? status,
        [FromQuery] string? channel,
        CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _listings.ListAsync(actor, status, channel, cancellationToken));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ListingDto>> Get(Guid id, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _listings.GetAsync(actor, id, cancellationToken));
    }

    [HttpPost]
    public async Task<ActionResult<ListingDto>> Create([FromBody] CreateListingRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _listings.CreateAsync(actor, request, cancellationToken));
    }

    [HttpPost("{id:guid}/ai/variant")]
    public async Task<IActionResult> SuggestVariant(Guid id, [FromBody] ListingVariantRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _listings.SuggestVariantAsync(actor, id, request.Seed, cancellationToken));
    }

    [HttpPut("{id:guid}/content")]
    public async Task<ActionResult<ListingDto>> UpdateContent(Guid id, [FromBody] UpdateListingContentRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _listings.UpdateContentAsync(actor, id, request, cancellationToken));
    }

    [HttpPost("precheck")]
    public async Task<ActionResult<IReadOnlyList<ListingPrecheckItem>>> Precheck(
        [FromBody] ListingPrecheckRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _listings.PrecheckAsync(actor, request, cancellationToken));
    }

    [HttpPost("bulk")]
    public async Task<ActionResult<BulkCreateListingsResponse>> BulkCreate([FromBody] BulkCreateListingsRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _listings.BulkCreateAsync(actor, request, cancellationToken));
    }

    [HttpPost("check")]
    public async Task<ActionResult<ListingCheckResponse>> Check([FromBody] ListingIdsRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _listings.CheckAsync(actor, request, cancellationToken));
    }

    [HttpPost("bulk-publish")]
    public async Task<ActionResult<BulkPublishResponse>> BulkPublish([FromBody] ListingIdsRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _listings.BulkPublishAsync(actor, request, cancellationToken));
    }

    [HttpPost("{id:guid}/publish")]
    public async Task<ActionResult<ListingDto>> Publish(Guid id, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _listings.QueuePublishAsync(actor, id, cancellationToken));
    }

    [HttpPost("{id:guid}/retry")]
    public async Task<ActionResult<ListingDto>> Retry(Guid id, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _listings.RetryAsync(actor, id, cancellationToken));
    }

    [HttpPost("{id:guid}/revise")]
    public async Task<ActionResult<ListingDto>> Revise(Guid id, [FromBody] ReviseListingRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _listings.ReviseAsync(actor, id, request, cancellationToken));
    }

    [HttpPost("{id:guid}/end")]
    public async Task<ActionResult<ListingDto>> End(Guid id, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _listings.EndAsync(actor, id, cancellationToken));
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        await _listings.DeleteAsync(actor, id, cancellationToken);
        return NoContent();
    }

    [HttpPost("bulk-delete")]
    public async Task<ActionResult<BulkDeleteListingsResponse>> BulkDelete([FromBody] ListingIdsRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _listings.BulkDeleteAsync(actor, request, cancellationToken));
    }
}

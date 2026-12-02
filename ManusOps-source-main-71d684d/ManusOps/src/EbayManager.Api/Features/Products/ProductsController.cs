using EbayManager.Api.Common.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EbayManager.Api.Features.Products;

[ApiController]
[Route("api/products")]
[Authorize]
public class ProductsController : ControllerBase
{
    private readonly ProductService _products;
    private readonly ImageProcessingService _imageProcessing;
    private readonly ProductEnrichmentService _enrichment;
    private readonly CurrentUserService _currentUser;

    public ProductsController(
        ProductService products,
        ImageProcessingService imageProcessing,
        ProductEnrichmentService enrichment,
        CurrentUserService currentUser)
    {
        _products = products;
        _imageProcessing = imageProcessing;
        _enrichment = enrichment;
        _currentUser = currentUser;
    }

    [HttpGet]
    public async Task<ActionResult<object>> List(
        [FromQuery] string? status,
        [FromQuery] string? channel,
        [FromQuery(Name = "tag")] string[]? tags,
        [FromQuery] string? assignee,
        [FromQuery] string? search,
        CancellationToken cancellationToken,
        [FromQuery] int? page = null, [FromQuery] int pageSize = 50,
        [FromQuery] string? sort = null, [FromQuery] string? dir = null)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        var result = await _products.ListAsync(actor, status, channel, cancellationToken, tags, assignee, search, page, pageSize, sort, dir);
        return Ok(page.HasValue ? (object)result : result.Items);
    }

    [HttpGet("tags")]
    public async Task<ActionResult<IReadOnlyList<ProductTagDto>>> Tags([FromQuery] string? channel, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _products.TagsAsync(actor, channel, cancellationToken));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ProductDto>> Get(Guid id, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _products.GetAsync(actor, id, cancellationToken));
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<ProductDto>> Save(Guid id, [FromBody] SaveProductRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _products.SaveAsync(actor, id, request, cancellationToken));
    }

    [HttpPost("{id:guid}/apply-template")]
    public async Task<ActionResult<ProductDto>> ApplyTemplate(
        Guid id,
        [FromBody] ApplyTemplateRequest request,
        CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _products.ApplyTemplateAsync(actor, id, request, cancellationToken));
    }

    [HttpPost("{id:guid}/aspects/map")]
    public async Task<ActionResult<ProductAspectMappingDto>> MapAspects(Guid id,
        [FromBody] MapProductAspectsRequest request,
        [FromServices] ProductAspectMappingService mapping,
        CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await mapping.MapAsync(actor, id, request, cancellationToken));
    }

    [HttpPost("{id:guid}/process-images")]
    public async Task<ActionResult<ImageProcessingResultDto>> ProcessImages(Guid id, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _imageProcessing.ProcessAsync(actor, id, cancellationToken));
    }

    [HttpPost("{id:guid}/enrichment/retry")]
    public async Task<ActionResult<object>> RetryEnrichment(Guid id, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        await _enrichment.RetryAsync(actor, id, cancellationToken);
        return Accepted(new { productId = id, status = "Processing" });
    }

    [HttpPost("{id:guid}/ai/apply")]
    public async Task<ActionResult<ProductDto>> ApplyAi(Guid id, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        await _enrichment.ApplyAiAsync(actor, id, cancellationToken);
        return Ok(await _products.GetAsync(actor, id, cancellationToken));
    }
}

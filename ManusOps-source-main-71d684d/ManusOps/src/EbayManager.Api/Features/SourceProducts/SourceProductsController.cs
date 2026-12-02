using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Features.ApiKeys;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace EbayManager.Api.Features.SourceProducts;

[ApiController]
[Route("api/source-products")]
public class SourceProductsController : ControllerBase
{
    private readonly SourceProductService _sourceProducts;
    private readonly ApiKeyService _apiKeys;
    private readonly CurrentUserService _currentUser;

    public SourceProductsController(
        SourceProductService sourceProducts,
        ApiKeyService apiKeys,
        CurrentUserService currentUser)
    {
        _sourceProducts = sourceProducts;
        _apiKeys = apiKeys;
        _currentUser = currentUser;
    }

    [HttpPost("import")]
    [AllowAnonymous]
    [EnableRateLimiting("import")]
    [RequestSizeLimit(1_000_000)]
    public async Task<ActionResult<ImportSourceProductResponse>> Import(
        [FromBody] ImportSourceProductRequest request,
        [FromHeader(Name = "X-Api-Key")] string? apiKey,
        CancellationToken cancellationToken)
    {
        var auth = await _apiKeys.AuthenticateAsync(apiKey, cancellationToken);
        var result = await _sourceProducts.ImportAsync(auth.User, auth.Key.TeamId, request ?? new ImportSourceProductRequest(), cancellationToken);
        return Ok(result);
    }

    [HttpGet]
    [Authorize]
    public async Task<ActionResult<object>> List(
        [FromQuery] string? source,
        [FromQuery] string? channel,
        CancellationToken cancellationToken,
        [FromQuery] int? page = null, [FromQuery] int pageSize = 50,
        [FromQuery] string? sort = null, [FromQuery] string? dir = null, [FromQuery] string? search = null)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        var result = await _sourceProducts.ListAsync(actor, source, channel, cancellationToken, page, pageSize, sort, dir, search);
        return Ok(page.HasValue ? (object)result : result.Items);
    }

    [HttpGet("{id:guid}")]
    [Authorize]
    public async Task<ActionResult<SourceProductDto>> Get(Guid id, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _sourceProducts.GetAsync(actor, id, cancellationToken));
    }

    [HttpPost("{id:guid}/convert")]
    [Authorize]
    public async Task<ActionResult<object>> Convert(Guid id, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        var productId = await _sourceProducts.ConvertAsync(actor, id, cancellationToken);
        return Ok(new { productId });
    }
}

[ApiController]
[Route("api/extension")]
public class ExtensionPingController : ControllerBase
{
    private readonly ApiKeyService _apiKeys;

    public ExtensionPingController(ApiKeyService apiKeys)
    {
        _apiKeys = apiKeys;
    }

    [HttpGet("ping")]
    [AllowAnonymous]
    [EnableRateLimiting("import")]
    public async Task<ActionResult<object>> Ping(
        [FromHeader(Name = "X-Api-Key")] string? apiKey,
        CancellationToken cancellationToken)
    {
        var auth = await _apiKeys.AuthenticateAsync(apiKey, cancellationToken);
        return Ok(new
        {
            ok = true,
            user = auth.User.Email,
            teamId = auth.Key.TeamId,
            teamName = auth.Key.Team?.Name
        });
    }
}

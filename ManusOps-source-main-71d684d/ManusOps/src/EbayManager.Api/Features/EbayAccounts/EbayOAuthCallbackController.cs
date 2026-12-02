using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace EbayManager.Api.Features.EbayAccounts;

[ApiController]
[Route("api/integrations/ebay")]
public class EbayOAuthCallbackController : ControllerBase
{
    private readonly EbayAccountService _accounts;
    private readonly ILogger<EbayOAuthCallbackController> _logger;

    public EbayOAuthCallbackController(EbayAccountService accounts, ILogger<EbayOAuthCallbackController> logger)
    {
        _accounts = accounts;
        _logger = logger;
    }

    [HttpGet("oauth/callback")]
    [AllowAnonymous]
    [EnableRateLimiting("oauth-callback")]
    public async Task<IActionResult> Callback(
        [FromQuery] string? code,
        [FromQuery] string? state,
        [FromQuery] string? error,
        CancellationToken cancellationToken)
    {
        _logger.LogInformation("Received eBay OAuth callback. HasCode={HasCode} HasState={HasState} HasError={HasError}",
            !string.IsNullOrWhiteSpace(code),
            !string.IsNullOrWhiteSpace(state),
            !string.IsNullOrWhiteSpace(error));

        var result = await _accounts.CompleteCallbackAsync(code, state, error, cancellationToken);
        return Redirect(result.FrontendUrl);
    }
}

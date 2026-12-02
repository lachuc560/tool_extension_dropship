using EbayManager.Api.Common.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EbayManager.Api.Features.EbayAccounts;

[ApiController]
[Route("api/ebay-accounts")]
[Authorize]
public class EbayAccountsController : ControllerBase
{
    private readonly EbayAccountService _accounts;
    private readonly CurrentUserService _currentUser;

    public EbayAccountsController(EbayAccountService accounts, CurrentUserService currentUser)
    {
        _accounts = accounts;
        _currentUser = currentUser;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<EbayAccountDto>>> List(CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _accounts.ListAsync(actor, cancellationToken));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<EbayAccountDto>> Get(Guid id, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _accounts.GetAsync(actor, id, cancellationToken));
    }

    [HttpGet("{id:guid}/listing-setup")]
    public async Task<ActionResult<EbayListingSetupDto>> ListingSetup(
        Guid id,
        [FromQuery] string? marketplaceId,
        CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _accounts.GetListingSetupAsync(actor, id, marketplaceId, cancellationToken));
    }

    [HttpPost("{id:guid}/sandbox-setup")]
    public async Task<ActionResult<EbayListingSetupDto>> BootstrapSandboxSetup(
        Guid id,
        [FromQuery] string? marketplaceId,
        CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _accounts.BootstrapSandboxListingSetupAsync(actor, id, marketplaceId, cancellationToken));
    }

    [HttpGet("{id:guid}/category-suggestions")]
    public async Task<ActionResult<IReadOnlyList<EbayCategorySuggestionDto>>> CategorySuggestions(
        Guid id,
        [FromQuery] string? q,
        [FromQuery] string? marketplaceId,
        CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _accounts.SuggestCategoriesAsync(actor, id, marketplaceId, q, cancellationToken));
    }

    [HttpPost("connect")]
    public async Task<ActionResult<ConnectEbayAccountResponse>> Connect(
        [FromBody] ConnectEbayAccountRequest request,
        CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        var result = await _accounts.StartConnectAsync(actor, request.TeamId, null, request.AllowOtherBrowser, cancellationToken);
        return Ok(result);
    }

    [HttpPost("{id:guid}/reconnect")]
    public async Task<ActionResult<ConnectEbayAccountResponse>> Reconnect(
        Guid id,
        [FromQuery] bool allowOtherBrowser,
        CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        var account = await _accounts.GetAsync(actor, id, cancellationToken);
        var result = await _accounts.StartConnectAsync(actor, account.TeamId, id, allowOtherBrowser, cancellationToken);
        return Ok(result);
    }

    [HttpPost("{id:guid}/disconnect")]
    public async Task<IActionResult> Disconnect(Guid id, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        await _accounts.DisconnectAsync(actor, id, cancellationToken);
        return NoContent();
    }

    /// <summary>Đồng bộ ngay đơn hàng + tài chính của một cửa hàng (inline). Người vận hành/quản trị; Kế toán bị chặn.</summary>
    [HttpPost("{id:guid}/sync")]
    public async Task<ActionResult<AccountSyncNowResult>> SyncNow(Guid id, [FromServices] AccountSyncNowService syncNow, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _accounts.SyncNowAsync(actor, id, syncNow, cancellationToken));
    }

    [HttpPost("{id:guid}/refresh")]
    public async Task<ActionResult<EbayAccountDto>> Refresh(Guid id, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _accounts.RefreshAsync(actor, id, cancellationToken));
    }

    [HttpPut("{id:guid}/listing-style-hint")]
    public async Task<ActionResult<EbayAccountDto>> UpdateStyleHint(Guid id, [FromBody] UpdateListingStyleHintRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _accounts.UpdateStyleHintAsync(actor, id, request.ListingStyleHint, cancellationToken));
    }

    [HttpPut("{id:guid}/display-name")]
    public async Task<ActionResult<EbayAccountDto>> Rename(
        Guid id,
        [FromBody] RenameEbayAccountRequest request,
        CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _accounts.RenameAsync(actor, id, request.DisplayName, cancellationToken));
    }

    [HttpPut("{id:guid}/assignments")]
    public async Task<ActionResult<EbayAccountDto>> Assign(
        Guid id,
        [FromBody] AssignEbayAccountRequest request,
        CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _accounts.AssignUsersAsync(actor, id, request.UserIds, cancellationToken));
    }
}

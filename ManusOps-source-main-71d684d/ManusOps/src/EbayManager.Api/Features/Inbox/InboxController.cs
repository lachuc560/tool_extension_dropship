using System.Text;
using System.Text.Json;
using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Integrations.Ebay;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace EbayManager.Api.Features.Inbox;

[ApiController]
[Route("api/inbox")]
[Authorize]
public class InboxController : ControllerBase
{
    private readonly InboxService _inbox;
    private readonly CurrentUserService _currentUser;

    public InboxController(InboxService inbox, CurrentUserService currentUser)
    {
        _inbox = inbox;
        _currentUser = currentUser;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ConversationDto>>> List(CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _inbox.ListAsync(actor, cancellationToken));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ConversationDto>> Get(Guid id, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _inbox.GetAsync(actor, id, cancellationToken));
    }

    [HttpPost("sync")]
    public async Task<ActionResult<object>> Sync([FromBody] InboxSyncRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        var synced = await _inbox.SyncNowAsync(actor, request.EbayAccountId, cancellationToken);
        return Ok(new { synced });
    }

    [HttpPost("mark-all-read")]
    public async Task<ActionResult<object>> MarkAllRead([FromBody] MarkAllReadRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        var marked = await _inbox.MarkAllReadAsync(actor, request, cancellationToken);
        return Ok(new { marked });
    }

    [HttpPost("{id:guid}/reply")]
    public async Task<ActionResult<ConversationDto>> Reply(Guid id, [FromBody] ReplyMessageRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _inbox.ReplyAsync(actor, id, request.Body, cancellationToken));
    }

    [HttpPost("{id:guid}/ai-reply")]
    public async Task<ActionResult<object>> SuggestReply(Guid id, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        var suggestion = await _inbox.SuggestReplyAsync(actor, id, cancellationToken);
        return Ok(new { reply = suggestion.Reply, source = suggestion.Source, label = "Đề xuất AI — chưa gửi" });
    }

    [HttpPut("{id:guid}/assignee")]
    public async Task<ActionResult<ConversationDto>> Assign(Guid id, [FromBody] AssignConversationRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _inbox.AssignAsync(actor, id, request, cancellationToken));
    }

    [HttpPut("{id:guid}/state")]
    public async Task<ActionResult<ConversationDto>> SetState(Guid id, [FromBody] ConversationStateRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _inbox.SetStateAsync(actor, id, request, cancellationToken));
    }

    [HttpPost("{id:guid}/notes")]
    public async Task<ActionResult<ConversationDto>> AddNote(Guid id, [FromBody] InternalNoteRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _inbox.AddNoteAsync(actor, id, request.Body, cancellationToken));
    }
}

[ApiController]
[Route("api/webhooks/ebay")]
public class EbayWebhooksController : ControllerBase
{
    private readonly InboxService _inbox;
    private readonly IEbayWebhookVerifier _verifier;
    private readonly IConfiguration _configuration;

    public EbayWebhooksController(InboxService inbox, IEbayWebhookVerifier verifier, IConfiguration configuration)
    {
        _inbox = inbox;
        _verifier = verifier;
        _configuration = configuration;
    }

    [AllowAnonymous]
    [EnableRateLimiting("webhook")]
    [HttpGet]
    public IActionResult Challenge([FromQuery] string? challenge_code)
    {
        if (string.IsNullOrWhiteSpace(challenge_code) || !_verifier.TryValidateChallenge(challenge_code, PublicEndpoint(), out var hash))
        {
            return Unauthorized(new { message = "Webhook eBay chưa được xác minh." });
        }

        return Ok(new { challengeResponse = hash });
    }

    [AllowAnonymous]
    [EnableRateLimiting("webhook")]
    [HttpPost]
    public async Task<IActionResult> Receive(CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(Request.Body, Encoding.UTF8);
        var body = await reader.ReadToEndAsync(cancellationToken);
        using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);
        var root = doc.RootElement;
        if (root.TryGetProperty("challengeCode", out var challenge))
        {
            if (_verifier.TryValidateChallenge(challenge.GetString() ?? string.Empty, PublicEndpoint(), out var hash))
            {
                return Ok(new { challengeResponse = hash });
            }

            return Unauthorized(new { message = "Webhook eBay chưa được xác minh." });
        }

        if (!await _verifier.IsAuthenticAsync(Request, body, cancellationToken))
        {
            return StatusCode(StatusCodes.Status412PreconditionFailed, new { message = "Chữ ký X-EBAY-SIGNATURE không hợp lệ." });
        }

        if (!EbayInboxNotification.TryParse(root, out var notification, out var error))
        {
            return BadRequest(new { message = error });
        }

        await _inbox.IngestWebhookAsync(notification, cancellationToken);
        return Ok(new { accepted = true });
    }

    private string PublicEndpoint()
    {
        var publicUrl = _configuration["PUBLIC_URL"];
        if (!string.IsNullOrWhiteSpace(publicUrl))
        {
            return $"{publicUrl.Trim().TrimEnd('/')}/api/webhooks/ebay";
        }

        return $"{Request.Scheme}://{Request.Host}{Request.PathBase}{Request.Path}";
    }
}

using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.ApiKeys;
using EbayManager.Api.Features.Trending.Research;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Trending.Agent;

/// <summary>/api/agent — AI agent (Muse / Grokbot) gọi bằng X-Api-Key loại Agent. Riêng nhận/trả việc terapeak cho cả khóa extension.</summary>
[ApiController]
[AllowAnonymous]
[Route("api/agent")]
public class AgentController : ControllerBase
{
    private static readonly ApiKeyKind[] AgentOnly = [ApiKeyKind.Agent];
    private static readonly ApiKeyKind[] WorkReaderOnly = [ApiKeyKind.WorkReader];
    private static readonly ApiKeyKind[] AgentOrExtension = [ApiKeyKind.Agent, ApiKeyKind.Extension];
    private readonly ApiKeyService _keys;
    private readonly AgentApiService _agent;

    public AgentController(ApiKeyService keys, AgentApiService agent)
    {
        _keys = keys;
        _agent = agent;
    }

    [HttpGet("guide")]
    public ContentResult Guide()
    {
        var baseUrl = $"{Request.Scheme}://{Request.Host}";
        return Content(AgentGuide.Build(baseUrl), "text/markdown; charset=utf-8");
    }

    [HttpGet("me")]
    public async Task<ActionResult<AgentMeDto>> Me([FromHeader(Name = "X-Api-Key")] string? apiKey, CancellationToken cancellationToken)
    {
        var key = await AuthAsync(apiKey, AgentOrExtension, cancellationToken);
        return Ok(await _agent.MeAsync(key, cancellationToken));
    }

    /// <summary>Chỉ đọc: việc nội bộ của team, cho app Manuswork (viec.manusops.com) hiện "việc đơn hàng" cho đúng người theo email.</summary>
    [HttpGet("work-tasks")]
    public async Task<ActionResult<IReadOnlyList<AgentWorkTaskRow>>> WorkTasks([FromHeader(Name = "X-Api-Key")] string? apiKey, CancellationToken cancellationToken)
    {
        // Khóa riêng, chỉ đọc: khóa agent (Muse, Grokbot) không đọc được email nhân viên, khóa này không gọi được đường ghi nào.
        var key = await AuthAsync(apiKey, WorkReaderOnly, cancellationToken);
        return Ok(await _agent.WorkTasksAsync(key, cancellationToken));
    }

    [HttpGet("keywords")]
    public async Task<ActionResult<IReadOnlyList<AgentKeywordRow>>> Keywords(
        [FromHeader(Name = "X-Api-Key")] string? apiKey, [FromQuery] string? status, [FromQuery] string? heat, [FromQuery] DateTimeOffset? since,
        CancellationToken cancellationToken, [FromQuery] int page = 1)
    {
        await AuthAsync(apiKey, AgentOnly, cancellationToken);
        return Ok(await _agent.KeywordsAsync(status, heat, since, page, cancellationToken));
    }

    [HttpPost("keywords")]
    public async Task<ActionResult<ResearchAddResult>> ProposeKeywords([FromHeader(Name = "X-Api-Key")] string? apiKey, [FromBody] AgentKeywordsRequest request, CancellationToken cancellationToken)
    {
        var key = await AuthAsync(apiKey, AgentOnly, cancellationToken);
        return Ok(await _agent.ProposeKeywordsAsync(key, request ?? new AgentKeywordsRequest(null), cancellationToken));
    }

    [HttpPost("sellers")]
    public async Task<ActionResult<ResearchAddResult>> ProposeSellers([FromHeader(Name = "X-Api-Key")] string? apiKey, [FromBody] AgentSellersRequest request, CancellationToken cancellationToken)
    {
        var key = await AuthAsync(apiKey, AgentOnly, cancellationToken);
        return Ok(await _agent.ProposeSellersAsync(key, request ?? new AgentSellersRequest(null), cancellationToken));
    }

    [HttpGet("products")]
    public async Task<ActionResult<IReadOnlyList<AgentProductRow>>> Products(
        [FromHeader(Name = "X-Api-Key")] string? apiKey, [FromQuery] string? status, [FromQuery] DateTimeOffset? since,
        CancellationToken cancellationToken, [FromQuery] int page = 1)
    {
        await AuthAsync(apiKey, AgentOnly, cancellationToken);
        return Ok(await _agent.ProductsAsync(status, since, page, cancellationToken));
    }

    [HttpPost("products")]
    public async Task<ActionResult<AgentProposeResult>> ProposeProducts([FromHeader(Name = "X-Api-Key")] string? apiKey, [FromBody] AgentProductsRequest request, CancellationToken cancellationToken)
    {
        var key = await AuthAsync(apiKey, AgentOnly, cancellationToken);
        return Ok(await _agent.ProposeProductsAsync(key, request ?? new AgentProductsRequest(null), cancellationToken));
    }

    [HttpPost("tasks/claim")]
    public async Task<ActionResult<IReadOnlyList<AgentTaskDto>>> Claim([FromHeader(Name = "X-Api-Key")] string? apiKey, [FromBody] AgentClaimRequest? request, CancellationToken cancellationToken)
    {
        var key = await AuthAsync(apiKey, AgentOrExtension, cancellationToken);
        return Ok(await _agent.ClaimAsync(key, request ?? new AgentClaimRequest(null), cancellationToken));
    }

    [HttpPost("tasks/{id:guid}/complete")]
    public async Task<ActionResult<object>> Complete([FromHeader(Name = "X-Api-Key")] string? apiKey, Guid id, [FromBody] AgentTaskResultRequest request, CancellationToken cancellationToken)
    {
        var key = await AuthAsync(apiKey, AgentOrExtension, cancellationToken);
        await _agent.CompleteAsync(key, id, request ?? new AgentTaskResultRequest(null, null), cancellationToken);
        return Ok(new { done = true });
    }

    [HttpPost("tasks/{id:guid}/fail")]
    public async Task<ActionResult<object>> Fail([FromHeader(Name = "X-Api-Key")] string? apiKey, Guid id, [FromBody] AgentFailRequest? request, CancellationToken cancellationToken)
    {
        var key = await AuthAsync(apiKey, AgentOrExtension, cancellationToken);
        await _agent.FailAsync(key, id, request ?? new AgentFailRequest(null), cancellationToken);
        return Ok(new { done = true });
    }

    /// <summary>Trả việc chưa làm về hàng, không tính lần thử (bị eBay chặn tốc độ / đăng xuất).</summary>
    [HttpPost("tasks/{id:guid}/release")]
    public async Task<ActionResult<object>> Release([FromHeader(Name = "X-Api-Key")] string? apiKey, Guid id, CancellationToken cancellationToken)
    {
        var key = await AuthAsync(apiKey, AgentOrExtension, cancellationToken);
        await _agent.ReleaseAsync(key, id, cancellationToken);
        return Ok(new { released = true });
    }

    private async Task<UserApiKey> AuthAsync(string? apiKey, ApiKeyKind[] allowed, CancellationToken cancellationToken)
    {
        var auth = await _keys.AuthenticateAsync(apiKey, cancellationToken, allowed);
        if (auth.User.Role != UserRole.SystemAdmin)
        {
            throw new Common.Errors.AppException(403, "Nghiên cứu chung yêu cầu khóa của quản trị hệ thống.", "forbidden");
        }

        // Khóa theo kịp role/team hiện tại của người tạo (AUDIT 2026-11-04): bị hạ khỏi Admin thì khóa agent ngừng,
        // chuyển sang team khác thì khóa của team cũ ngừng. SystemAdmin giữ nguyên (tạo khóa cho team bất kỳ).
        if (auth.User.Role != UserRole.SystemAdmin)
        {
            if (auth.Key.Kind is ApiKeyKind.Agent or ApiKeyKind.WorkReader && auth.User.Role != UserRole.TeamAdmin)
            {
                throw new Common.Errors.AppException(403, "Người tạo khóa agent không còn là Admin — tạo khóa mới.", "forbidden");
            }

            if (auth.User.TeamId != auth.Key.TeamId)
            {
                throw new Common.Errors.AppException(403, "Người tạo khóa đã chuyển team — tạo khóa mới cho team hiện tại.", "forbidden");
            }
        }

        return auth.Key;
    }
}

/// <summary>/api/trending/agents — Admin quản lý khóa agent và theo dõi hàng việc (tab Agent).</summary>
[ApiController]
[Authorize(Roles = "SystemAdmin")]
[Route("api/trending/agents")]
public class AgentKeysController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ApiKeyService _keys;
    private readonly CurrentUserService _currentUser;
    private readonly TimeProvider _time;

    public AgentKeysController(AppDbContext db, ApiKeyService keys, CurrentUserService currentUser, TimeProvider time)
    {
        _db = db;
        _keys = keys;
        _currentUser = currentUser;
        _time = time;
    }

    [HttpGet]
    public async Task<ActionResult<AgentOverviewDto>> Overview(CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        TrendingQueryService.EnsureCanManage(actor);
        var now = _time.GetUtcNow();
        var dayStart = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);
        var keys = await _db.UserApiKeys.AsNoTracking().Include(k => k.User)
            .Where(k => (k.Kind == ApiKeyKind.Agent || k.Kind == ApiKeyKind.WorkReader) && k.RevokedAt == null)
            // TeamAdmin chỉ thấy khóa agent/đọc việc của team mình; SystemAdmin thấy tất cả (AUDIT 2026-11-04).
            .Where(k => actor.Role == UserRole.SystemAdmin || k.TeamId == actor.TeamId)
            .OrderBy(k => k.CreatedAt).ToListAsync(cancellationToken);
        var keyDtos = new List<AgentKeyDto>();
        foreach (var key in keys)
        {
            keyDtos.Add(new AgentKeyDto(key.Id, key.Name, key.KeyPrefix, key.CreatedAt, key.LastUsedAt, key.User?.DisplayName,
                await _db.AgentTasks.CountAsync(t => t.LeasedByApiKeyId == key.Id && t.Status == AgentTaskStatus.Done && t.CompletedAt >= dayStart, cancellationToken),
                await _db.AgentTasks.CountAsync(t => t.LeasedByApiKeyId == key.Id && t.Status == AgentTaskStatus.Leased, cancellationToken),
                await _db.ResearchKeywords.CountAsync(k => k.CreatedByApiKeyId == key.Id && k.CreatedAt >= dayStart, cancellationToken),
                await _db.TrendingItems.CountAsync(i => i.ProposedByApiKeyId == key.Id && i.FirstSeenAt >= dayStart, cancellationToken),
                key.Kind.ToString()));
        }

        var recent = await _db.AgentTasks.AsNoTracking().OrderByDescending(t => t.CompletedAt ?? t.CreatedAt).Take(30).ToListAsync(cancellationToken);
        var keywordIds = recent.Where(t => t.KeywordId.HasValue).Select(t => t.KeywordId!.Value).Distinct().ToList();
        var keywordNames = await _db.ResearchKeywords.AsNoTracking().Where(k => keywordIds.Contains(k.Id)).ToDictionaryAsync(k => k.Id, k => k.Keyword, cancellationToken);
        var itemIds = recent.Where(t => t.TrendingItemId.HasValue).Select(t => t.TrendingItemId!.Value).Distinct().ToList();
        var itemNames = await _db.TrendingItems.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.EbayTitle ?? i.EbayItemId, cancellationToken);

        return Ok(new AgentOverviewDto(
            keyDtos,
            await _db.AgentTasks.CountAsync(t => t.Status == AgentTaskStatus.Queued && t.Type == AgentTaskType.Terapeak, cancellationToken),
            await _db.AgentTasks.CountAsync(t => t.Status == AgentTaskStatus.Queued && t.Type == AgentTaskType.AmazonMatch, cancellationToken),
            await _db.AgentTasks.CountAsync(t => t.Status == AgentTaskStatus.Leased, cancellationToken),
            await _db.AgentTasks.CountAsync(t => t.Status == AgentTaskStatus.Done && t.CompletedAt >= dayStart, cancellationToken),
            await _db.AgentTasks.CountAsync(t => t.Status == AgentTaskStatus.Failed && t.CompletedAt >= dayStart, cancellationToken),
            recent.Select(t => new AgentTaskRowDto(t.Id, AgentApiService.TaskTypeName(t.Type), t.Status.ToString(),
                t.Type == AgentTaskType.Terapeak
                    ? (t.KeywordId is { } kid && keywordNames.TryGetValue(kid, out var kw) ? kw : null)
                    : (t.TrendingItemId is { } iid && itemNames.TryGetValue(iid, out var title) ? title : null),
                t.CreatedAt, t.LeasedBy ?? t.CompletedBy, t.CompletedAt, t.Attempts, t.Error)).ToList(),
            $"{Request.Scheme}://{Request.Host}/api/agent/guide",
            await _db.AgentTasks.CountAsync(t => t.Status == AgentTaskStatus.Queued && t.Type == AgentTaskType.Import, cancellationToken)));
    }

    [HttpPost]
    public async Task<ActionResult<CreatedAgentKeyDto>> Create([FromBody] CreateAgentKeyRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        TrendingQueryService.EnsureCanManage(actor);
        var name = request?.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 60)
        {
            throw new Common.Errors.AppException(400, "Tên agent 1–60 ký tự (ví dụ Muse, Grokbot).", "validation_error",
                new Dictionary<string, string[]> { ["name"] = ["Tên agent 1–60 ký tự."] });
        }

        var teamId = actor.TeamId ?? await _db.Teams.Where(t => t.IsActive).OrderBy(t => t.CreatedAt).Select(t => (Guid?)t.Id).FirstOrDefaultAsync(cancellationToken)
            ?? throw new Common.Errors.AppException(409, "Chưa có team nào để gắn khóa agent.", "no_team");
        var kind = string.Equals(request?.Kind, nameof(ApiKeyKind.WorkReader), StringComparison.OrdinalIgnoreCase) ? ApiKeyKind.WorkReader : ApiKeyKind.Agent;
        var (plaintext, record) = await _keys.CreateAsync(actor, teamId, name, cancellationToken, kind);
        return Ok(new CreatedAgentKeyDto(record.Id, record.Name, record.KeyPrefix, plaintext, record.CreatedAt));
    }

    [HttpPost("{id:guid}/revoke")]
    public async Task<ActionResult<object>> Revoke(Guid id, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        TrendingQueryService.EnsureCanManage(actor);
        var key = await _db.UserApiKeys.FirstOrDefaultAsync(k => k.Id == id && (k.Kind == ApiKeyKind.Agent || k.Kind == ApiKeyKind.WorkReader)
                && (actor.Role == UserRole.SystemAdmin || k.TeamId == actor.TeamId), cancellationToken)
            ?? throw new Common.Errors.AppException(404, "Không tìm thấy khóa agent.", "not_found");
        key.RevokedAt = _time.GetUtcNow();
        _db.AuditLogs.Add(new AuditLog { Id = Guid.NewGuid(), ActorUserId = actor.Id, Action = "apikey.revoke_agent", EntityType = nameof(UserApiKey), EntityId = key.Id.ToString() });
        await _db.SaveChangesAsync(cancellationToken);
        return Ok(new { revoked = true });
    }
}

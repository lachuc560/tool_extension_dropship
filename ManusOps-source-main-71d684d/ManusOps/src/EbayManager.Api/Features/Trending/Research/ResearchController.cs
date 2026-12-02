using EbayManager.Api.Common.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EbayManager.Api.Features.Trending.Research;

/// <summary>
/// /api/trending/research — trang "Nên bán ngay", tab Keyword / Seller. Mọi vai trò trừ Kế toán xem và thêm keyword/seller, bấm quét ngay;
/// đổi trạng thái kho (tạm dừng / bỏ / duyệt keyword agent) cần quyền duyệt; cài đặt nhịp quét chỉ quản trị hệ thống.
/// </summary>
[ApiController]
[Authorize(Roles = "SystemAdmin")]
[Route("api/trending")]
public class ResearchController : ControllerBase
{
    private readonly ResearchQueryService _research;
    private readonly TrendingQueryService _trending;
    private readonly AgentTaskService _tasks;
    private readonly CurrentUserService _currentUser;

    public ResearchController(ResearchQueryService research, TrendingQueryService trending, AgentTaskService tasks, CurrentUserService currentUser)
    {
        _research = research;
        _trending = trending;
        _tasks = tasks;
        _currentUser = currentUser;
    }

    [HttpGet("research/overview")]
    public async Task<ActionResult<ResearchOverviewDto>> Overview(CancellationToken cancellationToken)
    {
        var actor = await ViewerAsync(cancellationToken);
        return Ok(await _research.OverviewAsync(actor, cancellationToken));
    }

    [HttpGet("research/keywords")]
    public async Task<ActionResult<ResearchKeywordPageDto>> Keywords(
        [FromQuery] string? status, [FromQuery] string? heat, [FromQuery] string? source, [FromQuery] string? search,
        [FromQuery] int? minScore, [FromQuery] bool? rising, [FromQuery] string? sort, [FromQuery] string? dir,
        CancellationToken cancellationToken, [FromQuery] int page = 1, [FromQuery] int pageSize = 50)
    {
        await ViewerAsync(cancellationToken);
        return Ok(await _research.ListKeywordsAsync(new ResearchKeywordQuery(status, heat, source, search, minScore, rising, sort, dir, page, pageSize), cancellationToken));
    }

    [HttpGet("research/keywords/{id:guid}")]
    public async Task<ActionResult<ResearchKeywordDetailDto>> Keyword(Guid id, CancellationToken cancellationToken)
    {
        await ViewerAsync(cancellationToken);
        return Ok(await _research.KeywordDetailAsync(id, cancellationToken));
    }

    [HttpPost("research/keywords")]
    public async Task<ActionResult<ResearchAddResult>> AddKeywords([FromBody] AddResearchTextRequest request, CancellationToken cancellationToken)
    {
        var actor = await ViewerAsync(cancellationToken);
        return Ok(await _research.AddKeywordsAsync(actor, request ?? new AddResearchTextRequest(null, null), cancellationToken));
    }

    [HttpPost("research/keywords/status")]
    public async Task<ActionResult<ReviewResult>> KeywordStatus([FromBody] ResearchStatusRequest request, CancellationToken cancellationToken)
    {
        var actor = await ViewerAsync(cancellationToken);
        TrendingQueryService.EnsureCanReview(actor);
        return Ok(await _research.SetKeywordStatusAsync(actor, request ?? new ResearchStatusRequest(null, null), cancellationToken));
    }

    [HttpPost("research/keywords/{id:guid}/run")]
    public async Task<ActionResult<object>> RunKeyword(Guid id, [FromBody] ResearchRunNowRequest? request, CancellationToken cancellationToken)
    {
        var actor = await ViewerAsync(cancellationToken);
        var terapeakQueued = await _research.RunKeywordNowAsync(actor, id, request?.Terapeak == true, cancellationToken);
        return Accepted(new { queued = true, terapeakQueued });
    }

    [HttpGet("research/sellers")]
    public async Task<ActionResult<ResearchSellerPageDto>> Sellers(
        [FromQuery] string? status, [FromQuery] string? search, [FromQuery] string? sort, [FromQuery] string? dir,
        CancellationToken cancellationToken, [FromQuery] int page = 1, [FromQuery] int pageSize = 50)
    {
        await ViewerAsync(cancellationToken);
        return Ok(await _research.ListSellersAsync(status, search, sort, dir, page, pageSize, cancellationToken));
    }

    [HttpPost("research/sellers")]
    public async Task<ActionResult<ResearchAddResult>> AddSellers([FromBody] AddResearchTextRequest request, CancellationToken cancellationToken)
    {
        var actor = await ViewerAsync(cancellationToken);
        return Ok(await _research.AddSellersAsync(actor, request ?? new AddResearchTextRequest(null, null), cancellationToken));
    }

    [HttpPost("research/sellers/status")]
    public async Task<ActionResult<ReviewResult>> SellerStatus([FromBody] ResearchStatusRequest request, CancellationToken cancellationToken)
    {
        var actor = await ViewerAsync(cancellationToken);
        TrendingQueryService.EnsureCanReview(actor);
        return Ok(await _research.SetSellerStatusAsync(actor, request ?? new ResearchStatusRequest(null, null), cancellationToken));
    }

    [HttpPost("research/sellers/{id:guid}/run")]
    public async Task<ActionResult<object>> RunSeller(Guid id, CancellationToken cancellationToken)
    {
        var actor = await ViewerAsync(cancellationToken);
        await _research.RunSellerNowAsync(actor, id, cancellationToken);
        return Accepted(new { queued = true });
    }

    [HttpGet("research/settings")]
    public async Task<ActionResult<ResearchSettingsDto>> Settings(CancellationToken cancellationToken)
    {
        await ViewerAsync(cancellationToken);
        return Ok(await _research.GetSettingsAsync(cancellationToken));
    }

    [HttpPut("research/settings")]
    public async Task<ActionResult<ResearchSettingsDto>> UpdateSettings([FromBody] ResearchSettingsDto request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        TrendingQueryService.EnsureSystemAdmin(actor);
        return Ok(await _research.UpdateSettingsAsync(actor, request, cancellationToken));
    }

    /// <summary>Duyệt / từ chối sản phẩm agent đề xuất.</summary>
    [HttpPost("review")]
    public async Task<ActionResult<ReviewResult>> Review([FromBody] ReviewRequest request, CancellationToken cancellationToken)
    {
        var actor = await ViewerAsync(cancellationToken);
        return Ok(await _trending.ReviewAsync(actor, request ?? new ReviewRequest(null, false), cancellationToken));
    }

    /// <summary>"Nhờ agent tìm nguồn" cho dòng chưa có ASIN.</summary>
    [HttpPost("{id:guid}/find-supplier")]
    public async Task<ActionResult<object>> FindSupplier(Guid id, CancellationToken cancellationToken)
    {
        var actor = await ViewerAsync(cancellationToken);
        var queued = await _trending.RequestSupplierAsync(actor, id, _tasks, cancellationToken);
        return Accepted(new { queued });
    }

    private async Task<Entities.User> ViewerAsync(CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        TrendingQueryService.EnsureCanView(actor);
        return actor;
    }
}

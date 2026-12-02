using EbayManager.Api.Common.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace EbayManager.Api.Features.AiStudio;

/// <summary>Thư viện template + ảnh (dùng chung) và mockup ảnh chính cho sản phẩm (AI Studio → Ảnh main / Thư viện template).</summary>
[ApiController]
[Authorize]
public class MockupController : ControllerBase
{
    private readonly MockupService _mockups;
    private readonly CurrentUserService _currentUser;

    public MockupController(MockupService mockups, CurrentUserService currentUser)
    {
        _mockups = mockups;
        _currentUser = currentUser;
    }

    [HttpGet("/media/{**path}")]
    [HttpHead("/media/{**path}")]
    [AllowAnonymous]
    public async Task<IActionResult> Media(string path, CancellationToken cancellationToken)
    {
        var actor = User.Identity?.IsAuthenticated == true ? await _currentUser.GetRequiredAsync(cancellationToken) : null;
        var bytes = await _mockups.ReadVisibleMediaAsync(actor, path, cancellationToken);
        Response.Headers.CacheControl = "private, no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
        return bytes is null ? NotFound() : File(bytes, path.EndsWith(".png", StringComparison.Ordinal) ? "image/png" : "image/jpeg");
    }

    [HttpGet("api/mockup/templates")]
    public async Task<ActionResult<IReadOnlyList<MockupTemplateDto>>> Templates(CancellationToken cancellationToken) =>
        Ok(await _mockups.ListTemplatesAsync(await _currentUser.GetRequiredAsync(cancellationToken), cancellationToken));

    [HttpPost("api/mockup/templates")]
    [EnableRateLimiting("media")]
    [RequestSizeLimit(2_000_000)]
    public async Task<ActionResult<MockupTemplateDto>> Create([FromBody] SaveMockupTemplateRequest request, CancellationToken cancellationToken) =>
        Ok(await _mockups.CreateTemplateAsync(await _currentUser.GetRequiredAsync(cancellationToken), request, cancellationToken));

    [HttpPut("api/mockup/templates/{id:guid}")]
    [EnableRateLimiting("media")]
    [RequestSizeLimit(2_000_000)]
    public async Task<ActionResult<MockupTemplateDto>> Update(Guid id, [FromBody] SaveMockupTemplateRequest request, CancellationToken cancellationToken) =>
        Ok(await _mockups.UpdateTemplateAsync(await _currentUser.GetRequiredAsync(cancellationToken), id, request, cancellationToken));

    [HttpPost("api/mockup/templates/{id:guid}/duplicate")]
    public async Task<ActionResult<MockupTemplateDto>> Duplicate(Guid id, CancellationToken cancellationToken) =>
        Ok(await _mockups.DuplicateTemplateAsync(await _currentUser.GetRequiredAsync(cancellationToken), id, cancellationToken));

    [HttpPost("api/mockup/templates/{id:guid}/default")]
    public async Task<ActionResult<MockupTemplateDto>> SetDefault(Guid id, CancellationToken cancellationToken) =>
        Ok(await _mockups.SetDefaultAsync(await _currentUser.GetRequiredAsync(cancellationToken), id, cancellationToken));

    [HttpDelete("api/mockup/templates/{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        await _mockups.DeleteTemplateAsync(await _currentUser.GetRequiredAsync(cancellationToken), id, cancellationToken);
        return NoContent();
    }

    [HttpGet("api/mockup/assets")]
    public async Task<ActionResult<IReadOnlyList<MockupAssetDto>>> Assets(CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _mockups.ListAssetsAsync(actor, cancellationToken));
    }

    [HttpPost("api/mockup/assets")]
    [EnableRateLimiting("media")]
    [RequestSizeLimit(MockupService.MaxUploadBytes + 200_000)]
    public async Task<ActionResult<MockupAssetDto>> Upload(IFormFile? file, CancellationToken cancellationToken) =>
        Ok(await _mockups.UploadAssetAsync(await _currentUser.GetRequiredAsync(cancellationToken), file, cancellationToken));

    [HttpDelete("api/mockup/assets/{id:guid}")]
    public async Task<IActionResult> DeleteAsset(Guid id, CancellationToken cancellationToken)
    {
        await _mockups.DeleteAssetAsync(await _currentUser.GetRequiredAsync(cancellationToken), id, cancellationToken);
        return NoContent();
    }

    /// <summary>Ảnh sản phẩm đã cắt viền (PNG) cho trình dựng mockup; X-White-Background: 1 khi ảnh gốc nền trắng / trong.</summary>
    [HttpGet("api/ai-studio/products/{id:guid}/images/{imageId:guid}/cutout")]
    [EnableRateLimiting("media")]
    public async Task<IActionResult> Cutout(Guid id, Guid imageId, CancellationToken cancellationToken)
    {
        var (png, white) = await _mockups.CutoutAsync(await _currentUser.GetRequiredAsync(cancellationToken), id, imageId, cancellationToken);
        Response.Headers["X-White-Background"] = white ? "1" : "0";
        Response.Headers.CacheControl = "private, max-age=3600";
        return File(png, "image/png");
    }

    [HttpPost("api/ai-studio/products/{id:guid}/mockup")]
    [EnableRateLimiting("media")]
    [RequestSizeLimit(MockupService.MaxMockupBytes + 200_000)]
    public async Task<ActionResult<ProductMockupDto>> ApplyMockup(Guid id, IFormFile? file, [FromForm] Guid? templateId, [FromForm] Guid? sourceImageId,
        CancellationToken cancellationToken) =>
        Ok(await _mockups.ApplyMockupAsync(await _currentUser.GetRequiredAsync(cancellationToken), id, file, templateId, sourceImageId,
            _mockups.PublicBase(Request), cancellationToken));

    [HttpDelete("api/ai-studio/products/{id:guid}/mockup")]
    public async Task<ActionResult<IReadOnlyList<string>>> RemoveMockup(Guid id, CancellationToken cancellationToken) =>
        Ok(await _mockups.RemoveMockupAsync(await _currentUser.GetRequiredAsync(cancellationToken), id, cancellationToken));
}

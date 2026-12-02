using EbayManager.Api.Integrations.Ebay;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace EbayManager.Api.Features.Config;

public class AppConfigDto
{
    /// <summary>"Production" hoặc "Sandbox" — UI dùng để hiện đúng cảnh báo môi trường.</summary>
    public string EbayEnvironment { get; set; } = "Sandbox";
    /// <summary>true khi đang chạy dữ liệu thật — UI phải bỏ nhãn "tiền không có thực".</summary>
    public bool IsProduction { get; set; }
}

/// <summary>
/// Cấu hình công khai cho frontend (không chứa secret). Anonymous vì trang đăng nhập
/// cũng cần biết môi trường để hiện dải băng đúng.
/// </summary>
[ApiController]
[Route("api/config")]
[AllowAnonymous]
public class AppConfigController : ControllerBase
{
    private readonly EbayAuthOptions _ebay;

    public AppConfigController(IOptions<EbayAuthOptions> ebay)
    {
        _ebay = ebay.Value;
    }

    [HttpGet]
    public ActionResult<AppConfigDto> Get()
    {
        var resolved = _ebay.ResolvedEnvironment;
        return Ok(new AppConfigDto
        {
            EbayEnvironment = resolved,
            IsProduction = string.Equals(resolved, "Production", StringComparison.OrdinalIgnoreCase)
        });
    }
}

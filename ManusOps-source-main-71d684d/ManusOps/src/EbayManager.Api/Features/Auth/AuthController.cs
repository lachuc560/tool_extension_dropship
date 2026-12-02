using EbayManager.Api.Common.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace EbayManager.Api.Features.Auth;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    public const string MediaCookieName = "manusops-media";
    private readonly AuthService _authService;
    private readonly CurrentUserService _currentUser;

    public AuthController(AuthService authService, CurrentUserService currentUser)
    {
        _authService = authService;
        _currentUser = currentUser;
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("login")]
    public async Task<ActionResult<LoginResponse>> Login([FromBody] LoginRequest request, CancellationToken cancellationToken)
    {
        var result = await _authService.LoginAsync(request ?? new LoginRequest(), cancellationToken);
        SetMediaCookie(result.AccessToken);
        return Ok(result);
    }

    [HttpPost("change-password")]
    [Authorize]
    [EnableRateLimiting("login")] // chặn dò mật khẩu hiện tại bằng JWT bị lộ (AUDIT 2026-11-04)
    public async Task<ActionResult<LoginResponse>> ChangePassword([FromBody] ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        var result = await _authService.ChangePasswordAsync(actor, request ?? new ChangePasswordRequest(), cancellationToken);
        SetMediaCookie(result.AccessToken);
        return Ok(result);
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<UserDto>> Me(CancellationToken cancellationToken)
    {
        var user = await _currentUser.GetRequiredAsync(cancellationToken);
        var authorization = Request.Headers.Authorization.ToString();
        if (authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) SetMediaCookie(authorization[7..].Trim());
        return Ok(UserDto.From(user));
    }
    [HttpPost("logout")]
    [AllowAnonymous]
    public IActionResult Logout()
    {
        Response.Cookies.Delete(MediaCookieName, MediaOptions());
        return NoContent();
    }

    private CookieOptions MediaOptions() => new() { Path = "/media", HttpOnly = true, Secure = Request.IsHttps, SameSite = SameSiteMode.Strict };
    private void SetMediaCookie(string token) => Response.Cookies.Append(MediaCookieName, token, MediaOptions());
}

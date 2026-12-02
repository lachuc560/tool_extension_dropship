using System.Security.Claims;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Common.Authorization;

public class CurrentUserService
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly AppDbContext _db;
    private User? _verifiedUser;

    public CurrentUserService(IHttpContextAccessor httpContextAccessor, AppDbContext db)
    {
        _httpContextAccessor = httpContextAccessor;
        _db = db;
    }

    public Task<User> GetRequiredAsync(CancellationToken cancellationToken = default) =>
        _verifiedUser is not null ? Task.FromResult(_verifiedUser) : ValidateAsync(_httpContextAccessor.HttpContext?.User, cancellationToken);

    public async Task<User> ValidateAsync(ClaimsPrincipal? principal, CancellationToken cancellationToken)
    {
        var value = principal?.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal?.FindFirstValue("sub");
        if (!Guid.TryParse(value, out var id))
        {
            throw new AppException(401, "Phiên đăng nhập không hợp lệ. Hãy đăng nhập lại.", "unauthorized");
        }

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);
        if (user is null || !user.IsActive)
        {
            throw new AppException(401, "Tài khoản không còn hiệu lực. Hãy đăng nhập lại.", "unauthorized");
        }

        // Token phải mang đúng SecurityStamp hiện tại: đổi mật khẩu, đổi role/team hoặc bị vô hiệu hoá
        // đều xoay stamp, nên token cũ (kể cả role cũ trong claim) không dùng được nữa.
        var stamp = principal?.FindFirstValue(Common.Jwt.JwtTokenService.SecurityStampClaim);
        if (!string.Equals(stamp, user.SecurityStamp, StringComparison.Ordinal))
        {
            throw new AppException(401, "Phiên đăng nhập đã hết hiệu lực. Hãy đăng nhập lại.", "session_expired");
        }

        // Team bị tạm dừng thì thành viên (trừ SystemAdmin) không dùng app được nữa (AUDIT 2026-11-04).
        if (user.Role != UserRole.SystemAdmin && user.TeamId is { } teamId
            && await _db.Teams.AnyAsync(t => t.Id == teamId && !t.IsActive, cancellationToken))
        {
            throw new AppException(401, "Team của bạn đã bị tạm dừng. Liên hệ quản trị viên.", "team_disabled");
        }

        _db.RestrictToActor(user);
        _verifiedUser = user;
        return user;
    }
}

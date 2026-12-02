using EbayManager.Api.Common.Errors;
using EbayManager.Api.Common.Jwt;
using EbayManager.Api.Common.Security;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;

namespace EbayManager.Api.Features.Auth;

public class AuthService
{
    private readonly AppDbContext _db;
    private readonly IPasswordHasher<User> _passwordHasher;
    private readonly JwtTokenService _jwt;
    private readonly IHostEnvironment _environment;
    private static readonly User TimingDummyUser = new();
    private static readonly Lazy<string> TimingDummyHash = new(() =>
        new PasswordHasher<User>().HashPassword(TimingDummyUser, Guid.NewGuid().ToString("N")));

    public AuthService(AppDbContext db, IPasswordHasher<User> passwordHasher, JwtTokenService jwt, IHostEnvironment environment)
    {
        _db = db;
        _passwordHasher = passwordHasher;
        _jwt = jwt;
        _environment = environment;
    }

    public async Task<LoginResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(request.Email))
        {
            errors["email"] = ["Nhập email."];
        }

        if (string.IsNullOrWhiteSpace(request.Password))
        {
            errors["password"] = ["Nhập mật khẩu."];
        }

        if (errors.Count > 0)
        {
            throw new AppException(400, "Thông tin đăng nhập chưa đủ.", "validation_error", errors);
        }

        var email = request.Email.Trim().ToLowerInvariant();
        var password = request.Password.Trim();
        if (_environment.IsProduction() && DefaultPasswords.IsForbidden(password))
        {
            throw new AppException(401, "Email hoặc mật khẩu không đúng.", "invalid_credentials");
        }
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == email, cancellationToken);
        if (user is null)
        {
            // Vẫn chạy PBKDF2 với hash giả để thời gian phản hồi không lộ email nào có tài khoản (AUDIT 2026-11-04).
            _passwordHasher.VerifyHashedPassword(TimingDummyUser, TimingDummyHash.Value, password);
            throw new AppException(401, "Email hoặc mật khẩu không đúng.", "invalid_credentials");
        }

        var verify = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, password);
        if (verify == PasswordVerificationResult.Failed)
        {
            throw new AppException(401, "Email hoặc mật khẩu không đúng.", "invalid_credentials");
        }

        if (!user.IsActive)
        {
            throw new AppException(403, "Tài khoản đã bị vô hiệu hóa. Liên hệ quản trị viên.", "account_disabled");
        }

        if (user.Role != UserRole.SystemAdmin && user.TeamId is { } teamId
            && await _db.Teams.AnyAsync(t => t.Id == teamId && !t.IsActive, cancellationToken))
        {
            throw new AppException(403, "Team của bạn đã bị tạm dừng. Liên hệ quản trị viên.", "team_disabled");
        }

        user.LastLoginAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);

        var (token, expiresAt) = _jwt.Create(user);
        return new LoginResponse
        {
            AccessToken = token,
            ExpiresAt = expiresAt,
            User = UserDto.From(user)
        };
    }

    /// <summary>Người dùng tự đổi mật khẩu. Xoay SecurityStamp nên mọi token cũ hết hiệu lực; trả token mới cho phiên hiện tại.</summary>
    public async Task<LoginResponse> ChangePasswordAsync(User actor, ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        var current = request.CurrentPassword?.Trim() ?? string.Empty;
        var next = request.NewPassword?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(current))
        {
            errors["currentPassword"] = ["Nhập mật khẩu hiện tại."];
        }

        if (DefaultPasswords.Validate(next) is string policyError)
        {
            errors["newPassword"] = [policyError];
        }
        else if (next == current)
        {
            errors["newPassword"] = ["Mật khẩu mới phải khác mật khẩu hiện tại."];
        }

        if (errors.Count > 0)
        {
            throw new AppException(400, "Dữ liệu đổi mật khẩu chưa hợp lệ.", "validation_error", errors);
        }

        var user = await _db.Users.FirstAsync(u => u.Id == actor.Id, cancellationToken);
        if (_passwordHasher.VerifyHashedPassword(user, user.PasswordHash, current) == PasswordVerificationResult.Failed)
        {
            throw new AppException(400, "Mật khẩu hiện tại không đúng.", "validation_error",
                new Dictionary<string, string[]> { ["currentPassword"] = ["Mật khẩu hiện tại không đúng."] });
        }

        user.PasswordHash = _passwordHasher.HashPassword(user, next);
        user.RotateSecurityStamp();
        _db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = user.Id,
            Action = "auth.password_change",
            EntityType = nameof(User),
            EntityId = user.Id.ToString(),
            CreatedAt = DateTimeOffset.UtcNow
        });
        await _db.SaveChangesAsync(cancellationToken);

        var (token, expiresAt) = _jwt.Create(user);
        return new LoginResponse { AccessToken = token, ExpiresAt = expiresAt, User = UserDto.From(user) };
    }
}

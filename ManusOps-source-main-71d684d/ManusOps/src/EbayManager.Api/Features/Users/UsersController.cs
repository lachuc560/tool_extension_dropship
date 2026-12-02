using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Common.Security;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Users;

public class ResetPasswordRequest
{
    public string NewPassword { get; set; } = string.Empty;
}

public class CreateUserRequest
{
    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Role { get; set; } = nameof(UserRole.Employee);
    public Guid? TeamId { get; set; }
}

[ApiController]
[Route("api/users")]
[Authorize]
public partial class UsersController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly CurrentUserService _currentUser;
    private readonly IPasswordHasher<User> _passwordHasher;

    public UsersController(AppDbContext db, CurrentUserService currentUser, IPasswordHasher<User> passwordHasher)
    {
        _db = db;
        _currentUser = currentUser;
        _passwordHasher = passwordHasher;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<UserDto>>> List(CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        var users = await _db.Users
            .AsNoTracking()
            .VisibleUsers(actor)
            .OrderBy(u => u.Email)
            .Select(u => UserDto.From(u))
            .ToListAsync(cancellationToken);
        return Ok(users);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<UserDto>> Get(Guid id, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        var user = await _db.Users.AsNoTracking().VisibleUsers(actor).FirstOrDefaultAsync(u => u.Id == id, cancellationToken);
        if (user is null)
        {
            return NotFound();
        }

        if (actor.Role != UserRole.SystemAdmin && user.TeamId != actor.TeamId)
        {
            return NotFound();
        }

        return Ok(UserDto.From(user));
    }

    /// <summary>
    /// Attribute [Authorize(Roles)] chỉ đọc role trong JWT (có thể cũ tới 8 giờ). Guard này đọc role hiện tại
    /// trong DB để user vừa bị hạ cấp không thể dùng token cũ tạo/sửa user.
    /// </summary>
    private static void RequireUserManager(User actor)
    {
        if (actor.Role is not (UserRole.SystemAdmin or UserRole.TeamAdmin))
        {
            throw new AppException(403, "Chỉ System Admin hoặc Team Admin được quản lý user.", "forbidden");
        }
    }

    [HttpPost]
    [Authorize(Roles = $"{nameof(UserRole.SystemAdmin)},{nameof(UserRole.TeamAdmin)}")]
    public async Task<ActionResult<UserDto>> Create([FromBody] CreateUserRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        RequireUserManager(actor);
        var errors = new Dictionary<string, string[]>();

        var email = request.Email?.Trim().ToLowerInvariant() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@'))
        {
            errors["email"] = ["Email không hợp lệ."];
        }

        if (DefaultPasswords.Validate(request.Password) is string passwordError)
        {
            errors["password"] = [passwordError];
        }

        var displayName = request.DisplayName?.Trim() ?? string.Empty;
        if (displayName.Length < 2)
        {
            errors["displayName"] = ["Nhập tên hiển thị."];
        }

        if (!Enum.TryParse<UserRole>(request.Role, true, out var role) || !Enum.IsDefined(role))
        {
            errors["role"] = ["Vai trò không hợp lệ."];
        }

        if (errors.Count > 0)
        {
            throw new AppException(400, "Dữ liệu user chưa hợp lệ.", "validation_error", errors);
        }

        if (actor.Role == UserRole.TeamAdmin)
        {
            if (role == UserRole.SystemAdmin)
            {
                throw new AppException(403, "Team Admin không được tạo System Admin.", "forbidden");
            }

            if (actor.TeamId is null || request.TeamId != actor.TeamId)
            {
                throw new AppException(403, "Bạn chỉ được tạo user trong team của mình.", "forbidden");
            }
        }

        if (role != UserRole.SystemAdmin && request.TeamId is null)
        {
            throw new AppException(400, "Team Admin và Employee phải thuộc một team.", "validation_error",
                new Dictionary<string, string[]> { ["teamId"] = ["Chọn team."] });
        }

        if (request.TeamId is Guid teamId)
        {
            if (!AccessRules.CanAccessTeam(actor, teamId))
            {
                return NotFound();
            }

            var teamExists = await _db.Teams.AnyAsync(t => t.Id == teamId && t.IsActive, cancellationToken);
            if (!teamExists)
            {
                throw new AppException(400, "Team không tồn tại hoặc đã bị vô hiệu hóa.", "validation_error",
                    new Dictionary<string, string[]> { ["teamId"] = ["Team không hợp lệ."] });
            }
        }

        var duplicate = await _db.Users.AnyAsync(u => u.Email == email, cancellationToken);
        if (duplicate)
        {
            throw new AppException(409, "Email đã được sử dụng.", "duplicate_email",
                new Dictionary<string, string[]> { ["email"] = ["Email đã được sử dụng."] });
        }

        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = email,
            DisplayName = displayName,
            Role = role,
            TeamId = role == UserRole.SystemAdmin ? null : request.TeamId,
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow
        };
        user.PasswordHash = _passwordHasher.HashPassword(user, request.Password);
        _db.Users.Add(user);
        _db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = actor.Id,
            Action = "user.create",
            EntityType = nameof(User),
            EntityId = user.Id.ToString(),
            MetadataJson = System.Text.Json.JsonSerializer.Serialize(new { email, role = role.ToString(), teamId = user.TeamId }),
            CreatedAt = DateTimeOffset.UtcNow
        });
        await _db.SaveChangesAsync(cancellationToken);

        return CreatedAtAction(nameof(Get), new { id = user.Id }, UserDto.From(user));
    }

    /// <summary>Admin đặt lại mật khẩu cho user trong phạm vi của mình. Token cũ của user đó bị vô hiệu.</summary>
    [HttpPost("{id:guid}/reset-password")]
    [Authorize(Roles = $"{nameof(UserRole.SystemAdmin)},{nameof(UserRole.TeamAdmin)}")]
    public async Task<IActionResult> ResetPassword(Guid id, [FromBody] ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        RequireUserManager(actor);
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);
        if (user is null || (actor.Role != UserRole.SystemAdmin && user.TeamId != actor.TeamId))
        {
            return NotFound();
        }

        if (actor.Role == UserRole.TeamAdmin && user.Role == UserRole.SystemAdmin)
        {
            throw new AppException(403, "Team Admin không được đặt lại mật khẩu System Admin.", "forbidden");
        }

        if (DefaultPasswords.Validate(request?.NewPassword) is string passwordError)
        {
            throw new AppException(400, "Mật khẩu mới chưa hợp lệ.", "validation_error",
                new Dictionary<string, string[]> { ["newPassword"] = [passwordError] });
        }

        user.PasswordHash = _passwordHasher.HashPassword(user, request!.NewPassword.Trim());
        user.RotateSecurityStamp();
        _db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = actor.Id,
            Action = "user.password_reset",
            EntityType = nameof(User),
            EntityId = user.Id.ToString(),
            CreatedAt = DateTimeOffset.UtcNow
        });
        await _db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = $"{nameof(UserRole.SystemAdmin)},{nameof(UserRole.TeamAdmin)}")]
    public async Task<ActionResult<UserDto>> Update(Guid id, [FromBody] UpdateUserRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        RequireUserManager(actor);
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);
        if (user is null || (actor.Role != UserRole.SystemAdmin && user.TeamId != actor.TeamId))
        {
            return NotFound();
        }

        if (actor.Role == UserRole.TeamAdmin && user.Role == UserRole.SystemAdmin)
        {
            throw new AppException(403, "Team Admin không được sửa System Admin.", "forbidden");
        }

        var changes = new Dictionary<string, object?>();

        if (!string.IsNullOrWhiteSpace(request.DisplayName) && request.DisplayName.Trim() != user.DisplayName)
        {
            if (request.DisplayName.Trim().Length < 2)
            {
                throw new AppException(400, "Tên hiển thị quá ngắn.", "validation_error",
                    new Dictionary<string, string[]> { ["displayName"] = ["Từ 2 ký tự."] });
            }

            changes["displayName"] = new { from = user.DisplayName, to = request.DisplayName.Trim() };
            user.DisplayName = request.DisplayName.Trim();
        }

        if (!string.IsNullOrWhiteSpace(request.Role))
        {
            if (!Enum.TryParse<UserRole>(request.Role, true, out var role) || !Enum.IsDefined(role))
            {
                throw new AppException(400, "Vai trò không hợp lệ.", "validation_error",
                    new Dictionary<string, string[]> { ["role"] = ["SystemAdmin, TeamAdmin, Employee hoặc Accountant."] });
            }

            if (role != user.Role)
            {
                if (actor.Role == UserRole.TeamAdmin && role == UserRole.SystemAdmin)
                {
                    throw new AppException(403, "Team Admin không được nâng ai lên System Admin.", "forbidden");
                }

                if (user.Role == UserRole.SystemAdmin && role != UserRole.SystemAdmin)
                {
                    var otherAdmins = await _db.Users.CountAsync(u => u.Role == UserRole.SystemAdmin && u.IsActive && u.Id != user.Id, cancellationToken);
                    if (otherAdmins == 0)
                    {
                        throw new AppException(409, "Không thể hạ cấp System Admin cuối cùng.", "last_admin");
                    }
                }

                if (role != UserRole.SystemAdmin && user.TeamId is null && request.TeamId is null)
                {
                    throw new AppException(400, "Vai trò này cần thuộc một team — chọn team kèm theo.", "validation_error",
                        new Dictionary<string, string[]> { ["teamId"] = ["Chọn team."] });
                }

                changes["role"] = new { from = user.Role.ToString(), to = role.ToString() };
                user.Role = role;
                user.RotateSecurityStamp();
                if (role == UserRole.SystemAdmin)
                {
                    user.TeamId = null;
                    await RemoveStoreAssignmentsAsync(user, changes, cancellationToken);
                }
            }
        }

        if (request.TeamId is Guid nextTeamId && user.Role != UserRole.SystemAdmin && nextTeamId != user.TeamId)
        {
            if (!AccessRules.CanAccessTeam(actor, nextTeamId))
            {
                return NotFound();
            }

            var teamExists = await _db.Teams.AnyAsync(t => t.Id == nextTeamId && t.IsActive, cancellationToken);
            if (!teamExists)
            {
                throw new AppException(400, "Team không tồn tại hoặc đã bị vô hiệu hóa.", "validation_error",
                    new Dictionary<string, string[]> { ["teamId"] = ["Team không hợp lệ."] });
            }

            changes["teamId"] = new { from = user.TeamId, to = nextTeamId };
            user.TeamId = nextTeamId;
            user.RotateSecurityStamp();
            // Quyền theo store của team cũ không được đi theo user sang team mới.
            await RemoveStoreAssignmentsAsync(user, changes, cancellationToken);
        }

        if (request.IsActive is bool isActive && isActive != user.IsActive)
        {
            if (user.Id == actor.Id && !isActive)
            {
                throw new AppException(409, "Không thể tự vô hiệu hóa chính mình.", "self_deactivate");
            }

            if (user.Role == UserRole.SystemAdmin && !isActive)
            {
                var otherAdmins = await _db.Users.CountAsync(u => u.Role == UserRole.SystemAdmin && u.IsActive && u.Id != user.Id, cancellationToken);
                if (otherAdmins == 0)
                {
                    throw new AppException(409, "Không thể vô hiệu hóa System Admin cuối cùng.", "last_admin");
                }
            }

            changes["isActive"] = new { from = user.IsActive, to = isActive };
            user.IsActive = isActive;
            user.RotateSecurityStamp();
        }

        if (request.CanReviewAgentProposals is bool canReview && canReview != user.CanReviewAgentProposals)
        {
            changes["canReviewAgentProposals"] = new { from = user.CanReviewAgentProposals, to = canReview };
            user.CanReviewAgentProposals = canReview;
        }

        if (changes.Count > 0)
        {
            _db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actor.Id,
                Action = "user.update",
                EntityType = nameof(User),
                EntityId = user.Id.ToString(),
                MetadataJson = System.Text.Json.JsonSerializer.Serialize(changes),
                CreatedAt = DateTimeOffset.UtcNow
            });
            await _db.SaveChangesAsync(cancellationToken);
        }

        return Ok(UserDto.From(user));
    }
}

public partial class UsersController
{
    private async Task RemoveStoreAssignmentsAsync(User user, Dictionary<string, object?> changes, CancellationToken cancellationToken)
    {
        var assignments = await _db.EbayAccountAssignments.Where(a => a.UserId == user.Id).ToListAsync(cancellationToken);
        if (assignments.Count == 0)
        {
            return;
        }

        _db.EbayAccountAssignments.RemoveRange(assignments);
        changes["storeAssignmentsRemoved"] = assignments.Count;
    }
}

public class UpdateUserRequest
{
    public string? DisplayName { get; set; }
    public string? Role { get; set; }
    public Guid? TeamId { get; set; }
    public bool? IsActive { get; set; }
    /// <summary>Cho nhân viên duyệt đề xuất của AI agent (trang Sản phẩm trending).</summary>
    public bool? CanReviewAgentProposals { get; set; }
}

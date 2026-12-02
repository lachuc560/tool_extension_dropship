using System.Security.Cryptography;
using System.Text;
using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.ApiKeys;

public class ApiKeyAuthResult
{
    public User User { get; set; } = null!;
    public UserApiKey Key { get; set; } = null!;
}

public class ApiKeyService
{
    private readonly AppDbContext _db;

    public ApiKeyService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<(string Plaintext, UserApiKey Record)> CreateAsync(
        User actor,
        Guid teamId,
        string name,
        CancellationToken cancellationToken,
        ApiKeyKind kind = ApiKeyKind.Extension,
        Guid? ownerUserId = null)
    {
        AccessRules.EnsureCanOperate(actor);
        if (!AccessRules.CanAccessTeam(actor, teamId))
        {
            throw new AppException(403, "Bạn không có quyền tạo API key cho team này.", "forbidden");
        }

        var team = await _db.Teams.FirstOrDefaultAsync(t => t.Id == teamId && t.IsActive, cancellationToken);
        if (team is null)
        {
            throw new AppException(400, "Team không hợp lệ.", "validation_error");
        }

        var ownerId = ownerUserId ?? actor.Id;
        if (ownerId != actor.Id)
        {
            if (actor.Role != UserRole.SystemAdmin || kind != ApiKeyKind.Extension)
                throw new AppException(403, "Chỉ quản trị hệ thống được cấp khóa Extension cho người khác.", "forbidden");
            if (!await _db.Users.AnyAsync(u => u.Id == ownerId && u.TeamId == teamId && u.IsActive &&
                (u.Role == UserRole.Employee || u.Role == UserRole.TeamAdmin), cancellationToken))
                throw new AppException(400, "Chọn thành viên bán hàng đang hoạt động trong team.", "invalid_key_owner");
        }
        var plaintext = $"emk_live_{Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant()}";
        var record = new UserApiKey
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            TeamId = teamId,
            Name = string.IsNullOrWhiteSpace(name) ? "Extension key" : name.Trim(),
            Kind = kind,
            KeyPrefix = plaintext[..16],
            KeyHash = Hash(plaintext),
            CreatedAt = DateTimeOffset.UtcNow
        };
        _db.UserApiKeys.Add(record);
        _db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = actor.Id,
            Action = kind == ApiKeyKind.Agent ? "apikey.create_agent" : kind == ApiKeyKind.WorkReader ? "apikey.create_work_reader" : "apikey.create",
            EntityType = nameof(UserApiKey),
            EntityId = record.Id.ToString(),
            CreatedAt = DateTimeOffset.UtcNow
        });
        await _db.SaveChangesAsync(cancellationToken);
        return (plaintext, record);
    }

    public async Task<IReadOnlyList<UserApiKey>> ListAsync(User actor, CancellationToken cancellationToken)
    {
        // Khóa agent quản lý ở trang Sản phẩm trending (tab Agent), không lẫn vào danh sách khóa extension.
        var query = _db.UserApiKeys.AsNoTracking().Include(k => k.Team).Include(k => k.User).Where(k => k.RevokedAt == null && k.Kind == ApiKeyKind.Extension);
        if (actor.Role != UserRole.SystemAdmin)
        {
            query = query.Where(k => k.UserId == actor.Id);
        }

        return await query.OrderByDescending(k => k.CreatedAt).ToListAsync(cancellationToken);
    }

    public async Task RevokeAsync(User actor, Guid id, CancellationToken cancellationToken)
    {
        var key = await _db.UserApiKeys.FirstOrDefaultAsync(k => k.Id == id, cancellationToken);
        if (key is null || (actor.Role != UserRole.SystemAdmin && key.UserId != actor.Id))
        {
            throw new AppException(404, "Không tìm thấy API key.", "not_found");
        }

        key.RevokedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Xác thực X-Api-Key. <paramref name="allowed"/> = loại khóa được dùng ở endpoint này (mặc định chỉ khóa extension) —
    /// khóa agent không nhập được sản phẩm, khóa extension không đề xuất được như agent.
    /// </summary>
    public async Task<ApiKeyAuthResult> AuthenticateAsync(string? plaintext, CancellationToken cancellationToken, IReadOnlyCollection<ApiKeyKind>? allowed = null)
    {
        if (string.IsNullOrWhiteSpace(plaintext) || plaintext.Length < 20 || !plaintext.StartsWith("emk_live_", StringComparison.Ordinal))
        {
            throw new AppException(401, "API key không hợp lệ.", "invalid_api_key");
        }

        var prefix = plaintext[..Math.Min(16, plaintext.Length)];
        var hash = Hash(plaintext);
        var matches = await _db.UserApiKeys
            .Include(k => k.User)
            .Include(k => k.Team)
            .Where(k => k.KeyPrefix == prefix && k.RevokedAt == null)
            .ToListAsync(cancellationToken);

        var record = matches.FirstOrDefault(k => CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(k.KeyHash),
            Encoding.UTF8.GetBytes(hash)));
        if (record is null || record.User is null || !record.User.IsActive || record.Team?.IsActive != true ||
            !AccessRules.CanAccessTeam(record.User, record.TeamId))
        {
            throw new AppException(401, "API key không hợp lệ hoặc đã bị thu hồi.", "invalid_api_key");
        }

        if (!(allowed ?? [ApiKeyKind.Extension]).Contains(record.Kind))
        {
            throw new AppException(403, record.Kind == ApiKeyKind.WorkReader
                ? "Khóa chỉ đọc việc nội bộ chỉ gọi được GET /api/agent/work-tasks."
                : record.Kind == ApiKeyKind.Agent
                ? "Khóa trợ lý AI chỉ dùng cho /api/agent — không nhập hay đăng sản phẩm được."
                : "Khóa extension không dùng được cho việc này.", "api_key_kind");
        }

        _db.RestrictToActor(record.User);
        record.LastUsedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
        return new ApiKeyAuthResult { User = record.User, Key = record };
    }

    private static string Hash(string plaintext)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(plaintext));
        return Convert.ToHexString(bytes);
    }
}

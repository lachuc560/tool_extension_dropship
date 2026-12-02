using System.Text.Json;
using EbayManager.Api.Common.Security;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Integrations.Zik;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Trending;

/// <summary>Lưu phiên ZIK vào ZikConnections — token và cookie mã hóa bằng khóa token-encryption của app.</summary>
public class DbZikSessionStore : IZikSessionStore
{
    private readonly AppDbContext _db;
    private readonly ITokenProtector _protector;
    private readonly ILogger<DbZikSessionStore> _logger;

    public DbZikSessionStore(AppDbContext db, ITokenProtector protector, ILogger<DbZikSessionStore> logger)
    {
        _db = db;
        _protector = protector;
        _logger = logger;
    }

    public async Task<ZikSession> LoadAsync(CancellationToken cancellationToken) =>
        ToSession(await _db.GetZikConnectionAsync(cancellationToken));

    public async Task<ZikSession> LoadFreshAsync(CancellationToken cancellationToken)
    {
        // AsNoTracking: không đè thay đổi đang chờ lưu của dòng đang theo dõi (bộ đếm lệnh của runner…).
        var row = await _db.ZikConnections.AsNoTracking().FirstOrDefaultAsync(x => x.Id == ZikConnection.SingletonId, cancellationToken);
        return row is null ? await LoadAsync(cancellationToken) : ToSession(row);
    }

    private ZikSession ToSession(ZikConnection row)
    {
        string? token = null;
        var cookies = new Dictionary<string, string>();
        try
        {
            if (!string.IsNullOrEmpty(row.EncryptedAccessToken)) token = _protector.Unprotect(row.EncryptedAccessToken);
            if (!string.IsNullOrEmpty(row.EncryptedCookies))
            {
                cookies = JsonSerializer.Deserialize<Dictionary<string, string>>(_protector.Unprotect(row.EncryptedCookies)) ?? cookies;
            }
        }
        catch (Exception ex) when (ex is System.Security.Cryptography.CryptographicException or FormatException or JsonException)
        {
            // Khóa đổi hoặc dữ liệu hỏng: bỏ phiên cũ, lần sau đăng nhập lại.
            _logger.LogWarning("Không giải mã được phiên ZIK đã lưu ({Error}); sẽ đăng nhập lại.", ex.GetType().Name);
            token = null;
            cookies = new Dictionary<string, string>();
        }

        return new ZikSession(token, token is null ? null : row.AccessTokenExpiresAt, cookies, row.LastLoginAt, row.LoginBlocked, row.SessionYieldUntil);
    }

    public async Task SaveAsync(ZikSession session, bool loggedIn, CancellationToken cancellationToken)
    {
        var row = await _db.GetZikConnectionAsync(cancellationToken);
        var stored = await _db.ZikConnections.AsNoTracking().FirstOrDefaultAsync(x => x.Id == ZikConnection.SingletonId, cancellationToken);
        // Gia hạn (không phải đăng nhập) mà DB đã có token hạn muộn hơn của job khác → giữ token đó.
        var keepStoredToken = !loggedIn && stored?.AccessTokenExpiresAt > session.AccessTokenExpiresAt;
        if (!keepStoredToken)
        {
            row.EncryptedAccessToken = session.AccessToken is null ? null : _protector.Protect(session.AccessToken);
            row.AccessTokenExpiresAt = session.AccessTokenExpiresAt;
            // Ghi cả cặp dù giá trị trùng ảnh chụp cũ: dòng đang theo dõi có thể đã lạc hậu so với DB (job khác vừa ghi).
            _db.Entry(row).Property(x => x.EncryptedAccessToken).IsModified = true;
            _db.Entry(row).Property(x => x.AccessTokenExpiresAt).IsModified = true;
        }

        row.EncryptedCookies = session.Cookies.Count == 0 ? null : _protector.Protect(JsonSerializer.Serialize(session.Cookies));
        row.LastLoginAt = session.LastLoginAt;
        row.LoginBlocked = session.LoginBlocked;
        if (loggedIn)
        {
            row.LastLoginError = null;
            row.SessionYieldUntil = null; // máy chủ đã lấy lại phiên
            row.ConnectedSince ??= session.LastLoginAt ?? DateTimeOffset.UtcNow;
        }
        row.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task SaveCookiesAsync(IReadOnlyDictionary<string, string> cookies, CancellationToken cancellationToken)
    {
        var row = await _db.GetZikConnectionAsync(cancellationToken);
        row.EncryptedCookies = cookies.Count == 0 ? null : _protector.Protect(JsonSerializer.Serialize(cookies));
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task RecordLoginErrorAsync(string error, bool block, DateTimeOffset attemptedAt, CancellationToken cancellationToken)
    {
        var row = await _db.GetZikConnectionAsync(cancellationToken);
        row.LastLoginError = error.Length <= 500 ? error : error[..500];
        row.LastLoginAt = attemptedAt;
        row.LoginBlocked = row.LoginBlocked || block;
        row.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task RecordSessionTakenAsync(DateTimeOffset takenAt, DateTimeOffset yieldUntil, CancellationToken cancellationToken)
    {
        var row = await _db.GetZikConnectionAsync(cancellationToken);
        row.SessionTakenAt = takenAt;
        row.SessionYieldUntil = yieldUntil;
        row.EncryptedAccessToken = null; // token đã chết; hết nhường thì đăng nhập mới
        row.AccessTokenExpiresAt = null;
        row.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
    }
}

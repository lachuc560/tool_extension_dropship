namespace EbayManager.Api.Entities;

public enum ApiKeyKind
{
    Extension = 0, // extension Chrome: nhập sản phẩm + (tùy chọn) tra Terapeak
    Agent = 1,     // AI agent (Muse / Grokbot): chỉ /api/agent — đề xuất, nhận việc tra cứu; không nhập / đăng gì
    WorkReader = 2 // App nội bộ Manuswork: chỉ GET /api/agent/work-tasks (đọc việc nội bộ của team); không đề xuất, không nhận việc, không ghi gì
}

public class UserApiKey
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public Guid TeamId { get; set; }
    public Team Team { get; set; } = null!;
    public string Name { get; set; } = "Extension key";
    public ApiKeyKind Kind { get; set; } = ApiKeyKind.Extension;
    public string KeyPrefix { get; set; } = string.Empty;
    public string KeyHash { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastUsedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public bool IsRevoked => RevokedAt is not null;
}

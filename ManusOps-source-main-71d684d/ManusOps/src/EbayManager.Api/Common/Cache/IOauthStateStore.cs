namespace EbayManager.Api.Common.Cache;

public class OAuthStatePayload
{
    public Guid UserId { get; set; }
    public Guid TeamId { get; set; }
    public Guid? EbayAccountId { get; set; }
    public string Environment { get; set; } = "Sandbox";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    /// <summary>SHA-256 của nonce lưu trong cookie trình duyệt đã bấm Kết nối; null với state seed thủ công (test).</summary>
    public string? BrowserNonceHash { get; set; }
}

public interface IOauthStateStore
{
    Task SaveAsync(string state, OAuthStatePayload payload, TimeSpan ttl, CancellationToken cancellationToken);
    Task<OAuthStatePayload?> ConsumeAsync(string state, CancellationToken cancellationToken);
}

namespace EbayManager.Api.Entities;

public class EbayAccount
{
    public string? ListingStyleHint { get; set; }
    public Guid Id { get; set; }
    public Guid TeamId { get; set; }
    public Team Team { get; set; } = null!;
    public string Environment { get; set; } = "Sandbox";
    public string EbayUserId { get; set; } = string.Empty;
    public string? Username { get; set; }
    public string? StoreName { get; set; }
    // Tên nội bộ do team tự đặt (UI-10) — khác StoreName là tên eBay trả về khi connect
    public string? DisplayName { get; set; }
    public string EncryptedAccessToken { get; set; } = string.Empty;
    public string EncryptedRefreshToken { get; set; } = string.Empty;
    public DateTimeOffset AccessTokenExpiresAt { get; set; }
    public DateTimeOffset? RefreshTokenExpiresAt { get; set; }
    public EbayAccountStatus Status { get; set; } = EbayAccountStatus.Active;
    public DateTimeOffset? LastSyncedAt { get; set; }
    public string? LastError { get; set; }
    public DateTimeOffset ConnectedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid ConnectedByUserId { get; set; }
    public DateTimeOffset? DisconnectedAt { get; set; }
    public Guid? DisconnectedByUserId { get; set; }

    // Số dư eBay báo qua seller_funds_summary (trọn đời tài khoản, không tự cộng trừ từ transaction 90 ngày)
    public decimal? TotalFunds { get; set; }
    public decimal? AvailableFunds { get; set; }
    public decimal? ProcessingFunds { get; set; }
    public decimal? OnHoldFunds { get; set; }
    public string? FundsCurrency { get; set; }
    public DateTimeOffset? FundsSyncedAt { get; set; }

    public ICollection<EbayAccountAssignment> Assignments { get; set; } = new List<EbayAccountAssignment>();
}

namespace EbayManager.Api.Entities;

/// <summary>
/// Kỳ payout từ eBay Finances API — chỉ ghi số sàn trả về, không bịa.
/// Unique theo (EbayAccountId, ExternalPayoutId); re-sync upsert không nhân đôi.
/// </summary>
public class Payout
{
    public Guid Id { get; set; }
    public Guid TeamId { get; set; }
    public Guid EbayAccountId { get; set; }
    public EbayAccount EbayAccount { get; set; } = null!;

    public string ExternalPayoutId { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "USD";
    /// <summary>Trạng thái sàn trả về nguyên văn: INITIATED / RETRYABLE_FAILED / SUCCEEDED / REVERSED…</summary>
    public string Status { get; set; } = string.Empty;
    public DateTimeOffset PayoutDate { get; set; }
    public int TransactionCount { get; set; }
    public DateTimeOffset SyncedAt { get; set; } = DateTimeOffset.UtcNow;
}

namespace EbayManager.Api.Entities;

public enum TransactionMatchStatus
{
    Unmatched = 0,      // chưa đối chiếu được vào đơn nào
    Matched = 1,        // tự match theo eBay order id
    ManualMatched = 2,  // kế toán match tay
    Ignored = 3,        // đánh dấu bỏ qua (có audit)
    /// <summary>
    /// Chi phí/khoản thu cấp CỬA HÀNG: eBay không gắn mã đơn nào (phí thuê shop, phí quảng cáo tháng, điều chỉnh…).
    /// Không bao giờ ghép được vào đơn nên KHÔNG đưa vào hàng chờ đối chiếu tay — tự phân loại, tính vào chi phí cửa hàng.
    /// </summary>
    StoreCharge = 4
}

/// <summary>
/// Dòng transaction từ eBay Finances API (SALE / REFUND / NON_SALE_CHARGE / SHIPPING_LABEL…).
/// Match được vào đơn → phí sàn của đơn chuyển sang nguồn Settled.
/// </summary>
public class SettlementTransaction
{
    public Guid Id { get; set; }
    public Guid TeamId { get; set; }
    public Guid EbayAccountId { get; set; }
    public EbayAccount EbayAccount { get; set; } = null!;

    public string ExternalTransactionId { get; set; } = string.Empty;
    /// <summary>ExternalPayoutId của kỳ payout chứa dòng này (nếu sàn trả về).</summary>
    public string? ExternalPayoutId { get; set; }
    /// <summary>eBay order id sàn ghi trên transaction (nếu có).</summary>
    public string? ExternalOrderId { get; set; }
    /// <summary>Đơn nội bộ đã match (null khi Unmatched/Ignored).</summary>
    public Guid? OrderId { get; set; }
    public EbayOrder? Order { get; set; }

    /// <summary>Loại sàn trả về nguyên văn: SALE / REFUND / NON_SALE_CHARGE / SHIPPING_LABEL / DISPUTE…</summary>
    public string TransactionType { get; set; } = string.Empty;
    /// <summary>Số tiền có dấu: dương = tiền về, âm = khấu trừ.</summary>
    public decimal Amount { get; set; }
    /// <summary>Tổng phí sàn trên dòng (totalFeeAmount) — null khi sàn không trả.</summary>
    public decimal? FeeAmount { get; set; }
    /// <summary>Riêng phí quảng cáo (Σ|amount| các marketplaceFees[] có feeType chứa AD_FEE) — null khi sàn không trả breakdown.</summary>
    public decimal? AdFeeAmount { get; set; }
    public string Currency { get; set; } = "USD";
    public DateTimeOffset TransactionDate { get; set; }
    public string? Memo { get; set; }

    public TransactionMatchStatus MatchStatus { get; set; } = TransactionMatchStatus.Unmatched;
    public Guid? MatchedByUserId { get; set; }
    public DateTimeOffset SyncedAt { get; set; } = DateTimeOffset.UtcNow;
}

namespace EbayManager.Api.Entities;

/// <summary>Nguồn của một con số tài chính — UI phải ghi nhãn khi là Estimated.</summary>
public enum FinanceSource
{
    None = 0,        // chưa có số
    Estimated = 1,   // tạm tính
    Settled = 2      // đã đối chiếu settlement
}

public enum ProductionCostSource
{
    None = 0,             // chưa có
    Actual = 1,           // chi phí NCC thực tế
    Cogs = 2,             // sổ giá vốn effective-dated
    EstimatedPercent = 3  // ước tính theo % cấu hình
}

/// <summary>
/// Tài chính per-order (1-1 với EbayOrder). Chỉ ghi số có nguồn thật —
/// không tự bịa phí sàn khi chưa có dữ liệu (để null + source None).
/// </summary>
public class OrderFinance
{
    public Guid Id { get; set; }
    public Guid OrderId { get; set; }
    public EbayOrder Order { get; set; } = null!;

    // Từ pricingSummary của eBay lúc sync đơn
    public decimal? ItemSubtotal { get; set; }
    public decimal? ShippingPaidByBuyer { get; set; }
    public decimal? TaxCollected { get; set; }
    public decimal? Discount { get; set; }
    public decimal? TotalReceived { get; set; }

    // Từ Finances API / settlement (phase sau) — null cho tới khi có thật
    public decimal? MarketplaceFee { get; set; }
    public FinanceSource MarketplaceFeeSource { get; set; } = FinanceSource.None;
    public decimal? ShippingCostMarketplace { get; set; }
    public FinanceSource ShippingCostSource { get; set; } = FinanceSource.None;

    public decimal? ProductionCost { get; set; }
    public ProductionCostSource ProductionCostSource { get; set; } = ProductionCostSource.None;

    public string Currency { get; set; } = "USD";
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

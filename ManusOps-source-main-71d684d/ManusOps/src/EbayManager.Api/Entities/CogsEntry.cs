namespace EbayManager.Api.Entities;

/// <summary>
/// Sổ giá vốn effective-dated: COGS của một đơn tính theo dòng có EffectiveFrom
/// muộn nhất nhưng không vượt quá ngày đặt đơn — sửa giá hôm nay không đổi số tháng đã chốt.
/// </summary>
public class CogsEntry
{
    public Guid Id { get; set; }
    public Guid TeamId { get; set; }
    public Guid ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public decimal CostPrice { get; set; }
    public string Currency { get; set; } = "USD";
    public DateTimeOffset EffectiveFrom { get; set; }
    public string? Note { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

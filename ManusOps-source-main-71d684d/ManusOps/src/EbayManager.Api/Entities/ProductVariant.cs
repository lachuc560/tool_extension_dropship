namespace EbayManager.Api.Entities;

/// <summary>
/// Biến thể size×màu của product (POD). Hiện là dữ liệu nội bộ phục vụ giá/tồn/COGS
/// và fulfill thủ công; push eBay vẫn theo SKU product (InventoryItemGroup làm phase sau).
/// </summary>
public class ProductVariant
{
    public Guid Id { get; set; }
    public Guid ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public string Size { get; set; } = string.Empty;
    public string Color { get; set; } = string.Empty;
    public string Sku { get; set; } = string.Empty;
    public decimal SalePrice { get; set; }
    public decimal? ListPrice { get; set; }
    public decimal? CostPrice { get; set; }
    public int Quantity { get; set; }
    public string? ImageUrl { get; set; }
    public int SortOrder { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

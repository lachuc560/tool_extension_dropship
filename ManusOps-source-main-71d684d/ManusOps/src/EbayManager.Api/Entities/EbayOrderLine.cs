namespace EbayManager.Api.Entities;

public class EbayOrderLine
{
    public Guid Id { get; set; }
    public Guid OrderId { get; set; }
    public EbayOrder Order { get; set; } = null!;
    public string LineItemId { get; set; } = string.Empty;
    public string? Sku { get; set; }
    public string Title { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal Price { get; set; }
    // null chỉ dành cho dòng cũ chưa đồng bộ lại; eBay vắng cờ = false sau O1.
    public bool? SoldViaAdCampaign { get; set; }
    public string? VariationSummary { get; set; }

    // legacyItemId từ Fulfillment API — khóa tra ảnh qua Browse API
    public string? ItemId { get; set; }
    // Ảnh listing từ Browse API get_item_by_legacy_id; null khi eBay không trả (listing đã kết thúc…)
    public string? ImageUrl { get; set; }
    // Tracking từ shipping_fulfillment của sàn — sàn là nguồn sự thật, re-sync được ghi đè
    public string? TrackingNumber { get; set; }
    public string? ShippingCarrier { get; set; }
}

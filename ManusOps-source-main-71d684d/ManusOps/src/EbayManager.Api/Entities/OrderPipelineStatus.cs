namespace EbayManager.Api.Entities;

/// <summary>
/// Trạng thái pipeline nội bộ của đơn — độc lập với trạng thái sàn (PaymentStatus/FulfillmentStatus từ eBay).
/// Fulfillment hiện làm thủ công: nhân viên tự chuyển trạng thái.
/// </summary>
public enum OrderPipelineStatus
{
    Unprocessed = 0,      // Chưa xử lý
    Queued = 1,           // Trong hàng đợi
    SentToSupplier = 2,   // Đã gửi NCC
    InProduction = 3,     // Đang sản xuất
    Shipped = 4,          // Đã ship
    Completed = 5,        // Hoàn tất
    Failed = 6,           // Thất bại
    Cancelled = 7         // Hủy
}

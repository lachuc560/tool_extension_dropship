namespace EbayManager.Api.Entities;

public class EbayOrder
{
    public Guid Id { get; set; }
    public Guid TeamId { get; set; }
    public Guid EbayAccountId { get; set; }
    public EbayAccount EbayAccount { get; set; } = null!;
    public string EbayOrderId { get; set; } = string.Empty;
    public string? BuyerUsername { get; set; }
    public decimal Total { get; set; }
    public string Currency { get; set; } = "USD";
    public string PaymentStatus { get; set; } = "UNKNOWN";
    public string FulfillmentStatus { get; set; } = "UNKNOWN";
    public string? ShippingSummary { get; set; }
    public DateTimeOffset OrderDate { get; set; }
    public DateTimeOffset? LastModifiedOnEbay { get; set; }
    public DateTimeOffset SyncedAt { get; set; } = DateTimeOffset.UtcNow;

    // SLA từ eBay (lineItemFulfillmentInstructions)
    public DateTimeOffset? ShipByDate { get; set; }
    public DateTimeOffset? DeliverByDate { get; set; }

    // Pipeline nội bộ — độc lập với trạng thái sàn, không bị re-sync ghi đè
    public OrderPipelineStatus PipelineStatus { get; set; } = OrderPipelineStatus.Unprocessed;
    public Guid? AssigneeUserId { get; set; }
    public User? Assignee { get; set; }
    public string? PaymentHoldReason { get; set; }
    public decimal? PaymentHoldAmount { get; set; }
    public DateTimeOffset? PaymentHoldExpectedRelease { get; set; }
    public string? PaymentHoldState { get; set; }
    public string? SalesRecordReference { get; set; }

    // ZIP giao hàng từ fulfillmentStartInstructions — chỉ lưu mã bưu chính, không lưu địa chỉ đầy đủ
    public string? ShipToPostalCode { get; set; }
    // Thành phố + bang giao hàng (không số nhà, đường) — hiện "ZIP thành phố, bang" ở danh sách đơn.
    public string? ShipToCity { get; set; }
    public string? ShipToState { get; set; }

    // cancelStatus.cancelState từ sàn (CANCEL_REQUESTED / CANCELED…) — null khi không có yêu cầu hủy
    public string? CancelState { get; set; }

    // Bố cục Đơn hàng kiểu Seller Hub (2026-09-04): tên người nhận, ngày thanh toán, ghi chú lúc thanh toán.
    /// <summary>fulfillmentStartInstructions.shippingStep.shipTo.fullName — tên hiển thị cạnh username như Seller Hub.</summary>
    public string? BuyerName { get; set; }
    /// <summary>paymentSummary.payments[].paymentDate sớm nhất — cột "Ngày thanh toán".</summary>
    public DateTimeOffset? PaidAt { get; set; }
    /// <summary>buyerCheckoutNotes — ghi chú người mua lúc thanh toán (ví dụ đời xe), hiện thành dải vàng dưới đơn.</summary>
    public string? BuyerCheckoutNote { get; set; }

    // L16: đội Fulfillment "kéo đơn" về xử lý — ghi nhận lúc nào, ai, và ghi chú (mã đơn NCC, lưu ý đóng gói…).
    public DateTimeOffset? PulledAt { get; set; }
    public Guid? PulledByUserId { get; set; }
    public User? PulledBy { get; set; }
    public string? FulfillmentNote { get; set; }

    public OrderFinance? Finance { get; set; }
    public ICollection<EbayOrderLine> Lines { get; set; } = new List<EbayOrderLine>();
}

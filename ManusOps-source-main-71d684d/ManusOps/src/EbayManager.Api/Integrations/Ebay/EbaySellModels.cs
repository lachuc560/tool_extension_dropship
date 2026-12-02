namespace EbayManager.Api.Integrations.Ebay;

public class EbaySellException : Exception
{
    public int HttpStatus { get; }
    public string? ErrorId { get; }
    public string? Domain { get; }
    public string? Category { get; }
    public string? Field { get; }
    public bool IsTransient { get; }

    public EbaySellException(
        string message,
        int httpStatus,
        string? errorId = null,
        string? domain = null,
        string? category = null,
        string? field = null,
        bool isTransient = false)
        : base(message)
    {
        HttpStatus = httpStatus;
        ErrorId = errorId;
        Domain = domain;
        Category = category;
        Field = field;
        IsTransient = isTransient;
    }
}

public class InventoryItemRequest
{
    public string Sku { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public IReadOnlyList<string> ImageUrls { get; set; } = [];
    public IReadOnlyDictionary<string, string[]> Aspects { get; set; } = new Dictionary<string, string[]>();
    public string Condition { get; set; } = "NEW";
    public int Availability { get; set; }
    public string MerchantLocationKey { get; set; } = "default";
    // Định danh sản phẩm eBay đọc từ product.* — nhiều danh mục đòi Brand + MPN hoặc UPC/EAN trước khi cho publish.
    public string? Brand { get; set; }
    public string? Mpn { get; set; }
    public IReadOnlyList<string> Upc { get; set; } = [];
    public IReadOnlyList<string> Ean { get; set; } = [];
}

public class CreateOfferRequest
{
    public string Sku { get; set; } = string.Empty;
    public string MarketplaceId { get; set; } = "EBAY_US";
    public string CategoryId { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public string Currency { get; set; } = "USD";
    public int Quantity { get; set; }
    public string ListingDescription { get; set; } = string.Empty;
    public string MerchantLocationKey { get; set; } = "default";
    public string FulfillmentPolicyId { get; set; } = string.Empty;
    public string PaymentPolicyId { get; set; } = string.Empty;
    public string ReturnPolicyId { get; set; } = string.Empty;
    public string Format { get; set; } = "FIXED_PRICE";
}

public class EbayOffer
{
    public string OfferId { get; set; } = string.Empty;
    public string Sku { get; set; } = string.Empty;
    public string MarketplaceId { get; set; } = "EBAY_US";
    public string Status { get; set; } = "UNPUBLISHED";
    public string? ListingId { get; set; }
    public decimal Price { get; set; }
    public int Quantity { get; set; }
}

public class PublishOfferResult
{
    public string ListingId { get; set; } = string.Empty;
}

public class VariationSpecification
{
    public string Name { get; set; } = string.Empty;
    public IReadOnlyList<string> Values { get; set; } = [];
}

public class InventoryItemGroupRequest
{
    public string InventoryItemGroupKey { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public IReadOnlyList<string> ImageUrls { get; set; } = [];
    public IReadOnlyDictionary<string, string[]> Aspects { get; set; } = new Dictionary<string, string[]>();
    public IReadOnlyList<string> VariantSkus { get; set; } = [];
    public IReadOnlyList<VariationSpecification> Specifications { get; set; } = [];
    public IReadOnlyList<string> AspectsImageVariesBy { get; set; } = [];
}

/// <summary>Danh mục eBay từ Taxonomy API; `Leaf` = danh mục lá (chỉ danh mục lá mới đăng được).</summary>
public class EbayCategorySuggestion
{
    public string CategoryId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public bool Leaf { get; set; }
}

public class CategoryAspect
{
    public string Name { get; set; } = string.Empty;
    public bool Required { get; set; }
    public bool Recommended { get; set; }
    public string Usage { get; set; } = "OPTIONAL";
    public string Mode { get; set; } = "FREE_TEXT";
    public string Cardinality { get; set; } = "SINGLE";
    public string DataType { get; set; } = "STRING";
    public int? MaxLength { get; set; }
    public bool EnabledForVariations { get; set; }
    public IReadOnlyList<string> Values { get; set; } = [];
    public bool ValuesTruncated { get; set; }
}

/// <summary>Tên + ảnh listing từ Browse API (tra theo legacyItemId).</summary>
public record RemoteItemSummary(string Title, string? ImageUrl);

/// <summary>fulfillmentStartInstructions[0].shippingStep của một đơn: người nhận + địa chỉ + dịch vụ vận chuyển người mua chọn.</summary>
public class RemoteShipTo
{
    public string? FullName { get; set; }
    public string? AddressLine1 { get; set; }
    public string? AddressLine2 { get; set; }
    public string? City { get; set; }
    public string? StateOrProvince { get; set; }
    public string? PostalCode { get; set; }
    public string? CountryCode { get; set; }
    public string? ShippingServiceCode { get; set; }
}

public class RemoteOrder
{
    public string OrderId { get; set; } = string.Empty;
    public string? BuyerUsername { get; set; }
    public decimal Total { get; set; }
    public string Currency { get; set; } = "USD";
    public string PaymentStatus { get; set; } = "UNKNOWN";
    public string FulfillmentStatus { get; set; } = "UNKNOWN";
    public string? ShippingSummary { get; set; }
    public DateTimeOffset CreationDate { get; set; }
    public DateTimeOffset? LastModified { get; set; }
    public DateTimeOffset? ShipByDate { get; set; }
    public DateTimeOffset? DeliverByDate { get; set; }
    public decimal? ItemSubtotal { get; set; }
    public decimal? ShippingPaidByBuyer { get; set; }
    public decimal? TaxCollected { get; set; }
    public decimal? Discount { get; set; }
    public string? PaymentHoldReason { get; set; }
    public decimal? PaymentHoldAmount { get; set; }
    public DateTimeOffset? PaymentHoldExpectedRelease { get; set; }
    public string? PaymentHoldState { get; set; }
    public string? SalesRecordReference { get; set; }
    public decimal? TotalMarketplaceFee { get; set; }
    /// <summary>ZIP giao hàng (fulfillmentStartInstructions.shippingStep.shipTo.contactAddress.postalCode).</summary>
    public string? ShipToPostalCode { get; set; }
    /// <summary>Thành phố + bang giao hàng (shipTo.contactAddress.city / stateOrProvince) — Minsu cần "tên + ZIP + thành phố" ở danh sách đơn; vẫn không lưu số nhà, đường.</summary>
    public string? ShipToCity { get; set; }
    public string? ShipToState { get; set; }
    /// <summary>Tên người nhận (shipTo.fullName) — chỉ tên, không lưu địa chỉ.</summary>
    public string? BuyerName { get; set; }
    /// <summary>Ngày thanh toán sớm nhất trong paymentSummary.payments.</summary>
    public DateTimeOffset? PaidAt { get; set; }
    /// <summary>buyerCheckoutNotes.</summary>
    public string? BuyerCheckoutNote { get; set; }
    /// <summary>true khi đơn có fulfillmentHrefs — mới đáng gọi shipping_fulfillment lấy tracking.</summary>
    public bool HasFulfillments { get; set; }
    /// <summary>cancelStatus.cancelState nguyên văn từ sàn: NONE_REQUESTED / CANCEL_REQUESTED / CANCELED…</summary>
    public string? CancelState { get; set; }
    public List<RemoteOrderLine> Lines { get; set; } = [];
}

public class RemoteOrderLine
{
    public string LineItemId { get; set; } = string.Empty;
    public string? Sku { get; set; }
    public string Title { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal Price { get; set; }
    public bool SoldViaAdCampaign { get; set; }
    public string? VariationSummary { get; set; }
    /// <summary>legacyItemId — khóa tra ảnh listing qua Browse API.</summary>
    public string? ItemId { get; set; }
}

/// <summary>Một shipping fulfillment của đơn — tracking + carrier + các line nó phủ (rỗng = cả đơn).</summary>
public class RemoteShipment
{
    public string? TrackingNumber { get; set; }
    public string? Carrier { get; set; }
    public List<string> LineItemIds { get; set; } = [];
}

public class OrderPage
{
    public List<RemoteOrder> Orders { get; set; } = [];
    public string? NextOffset { get; set; }
}

public class RemoteMessage
{
    public string MessageId { get; set; } = string.Empty;
    public string ConversationId { get; set; } = string.Empty;
    /// <summary>Đối tác của cửa hàng trong hội thoại. Khi có SenderUsername/RecipientUsername thì InboxService tự suy ra.</summary>
    public string BuyerUsername { get; set; } = string.Empty;
    public string? ItemId { get; set; }
    public string Body { get; set; } = string.Empty;
    public string? Subject { get; set; }
    public DateTimeOffset SentAt { get; set; }
    public string Direction { get; set; } = "Inbound";
    /// <summary>`senderUsername` theo eBay Message API — có thể là chính cửa hàng (tin mình gửi trên eBay).</summary>
    public string? SenderUsername { get; set; }
    /// <summary>`recipientUsername` theo eBay Message API.</summary>
    public string? RecipientUsername { get; set; }
    /// <summary>`readStatus` theo eBay Message API; null khi eBay không gửi trường này.</summary>
    public bool? ReadOnEbay { get; set; }
    /// <summary>Tệp eBay đính kèm; app chỉ giữ URL, không tải hoặc rehost nội dung.</summary>
    public List<(string Type, string Url, string? Name)> MediaUrls { get; set; } = [];
}

public class RemoteConversation
{
    public string ConversationId { get; set; } = string.Empty;
    public string? ConversationType { get; set; }
    public string OtherPartyUsername { get; set; } = string.Empty;
    public string? ItemId { get; set; }
    public DateTimeOffset LastModified { get; set; }
    /// <summary>`unreadCount` theo eBay Message API; null khi eBay không gửi trường này.</summary>
    public int? UnreadCount { get; set; }
    public List<RemoteMessage> Messages { get; set; } = [];
}

public class ConversationPage
{
    public List<RemoteConversation> Conversations { get; set; } = [];
    public string? NextOffset { get; set; }
}

/// <summary>Số dư eBay báo qua GET /sell/finances/v1/seller_funds_summary — số trọn đời, không suy ra từ transaction.</summary>
public class RemoteFundsSummary
{
    public decimal? TotalFunds { get; set; }
    public decimal? AvailableFunds { get; set; }
    public decimal? ProcessingFunds { get; set; }
    public decimal? OnHoldFunds { get; set; }
    public string? Currency { get; set; }
}

public class EbayNamedOption
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
    public string? Detail { get; set; }
}

public class EbayListingSetup
{
    public string MarketplaceId { get; set; } = "EBAY_US";
    public IReadOnlyList<EbayNamedOption> Locations { get; set; } = [];
    public IReadOnlyList<EbayNamedOption> FulfillmentPolicies { get; set; } = [];
    public IReadOnlyList<EbayNamedOption> PaymentPolicies { get; set; } = [];
    public IReadOnlyList<EbayNamedOption> ReturnPolicies { get; set; } = [];
}

public class RemotePayout
{
    public string PayoutId { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "USD";
    public string Status { get; set; } = string.Empty;
    public DateTimeOffset PayoutDate { get; set; }
    public int TransactionCount { get; set; }
}

public class PayoutPage
{
    public List<RemotePayout> Payouts { get; set; } = [];
    public string? NextOffset { get; set; }
}

public class RemoteTransaction
{
    public string TransactionId { get; set; } = string.Empty;
    public string? PayoutId { get; set; }
    public string? OrderId { get; set; }
    public string TransactionType { get; set; } = string.Empty;
    /// <summary>Số có dấu: dương = tiền về (CREDIT), âm = khấu trừ (DEBIT).</summary>
    public decimal Amount { get; set; }
    public decimal? TotalFeeAmount { get; set; }
    /// <summary>Riêng phí quảng cáo: Σ|amount| các marketplaceFees[] có feeType chứa "AD_FEE" — null khi sàn không trả breakdown.</summary>
    public decimal? AdFeeAmount { get; set; }
    public string Currency { get; set; } = "USD";
    public DateTimeOffset TransactionDate { get; set; }
    public string? Memo { get; set; }
}

public class TransactionPage
{
    public List<RemoteTransaction> Transactions { get; set; } = [];
    public string? NextOffset { get; set; }
}

public interface IEbaySellClient
{
    Task UpsertInventoryItemAsync(string accessToken, InventoryItemRequest item, CancellationToken cancellationToken);
    Task<EbayOffer?> FindOfferBySkuAsync(string accessToken, string sku, string marketplaceId, CancellationToken cancellationToken);
    Task<EbayOffer> CreateOfferAsync(string accessToken, CreateOfferRequest request, CancellationToken cancellationToken);
    Task UpdateOfferAsync(string accessToken, string offerId, CreateOfferRequest request, CancellationToken cancellationToken);
    Task<PublishOfferResult> PublishOfferAsync(string accessToken, string offerId, CancellationToken cancellationToken);
    Task UpsertInventoryItemGroupAsync(string accessToken, InventoryItemGroupRequest group, CancellationToken cancellationToken);
    Task<PublishOfferResult> PublishByInventoryItemGroupAsync(string accessToken, string inventoryItemGroupKey, string marketplaceId, CancellationToken cancellationToken);
    Task<EbayOffer> GetOfferAsync(string accessToken, string offerId, CancellationToken cancellationToken);
    Task WithdrawOfferAsync(string accessToken, string offerId, CancellationToken cancellationToken);
    Task<IReadOnlyList<CategoryAspect>> GetCategoryAspectsAsync(string accessToken, string marketplaceId, string categoryId, CancellationToken cancellationToken);
    Task<string?> GetCategoryTreeVersionAsync(string accessToken, string marketplaceId, CancellationToken cancellationToken);
    Task<IReadOnlyList<EbayCategorySuggestion>> SuggestCategoriesAsync(string accessToken, string marketplaceId, string query, CancellationToken cancellationToken);
    /// <summary>null khi danh mục không tồn tại trên cây danh mục của sàn.</summary>
    Task<EbayCategorySuggestion?> GetCategoryAsync(string accessToken, string marketplaceId, string categoryId, CancellationToken cancellationToken);
    Task<EbayListingSetup> GetListingSetupAsync(string accessToken, string marketplaceId, CancellationToken cancellationToken);
    /// <summary>Chỉ dùng trên Sandbox: tự opt-in SELLING_POLICY_MANAGEMENT và tạo policy/location mặc định nếu tài khoản test chưa có.</summary>
    Task<EbayListingSetup> BootstrapSandboxListingSetupAsync(string accessToken, string marketplaceId, CancellationToken cancellationToken);
    Task<OrderPage> GetOrdersAsync(string accessToken, DateTimeOffset modifiedAfter, string? offset, int limit, CancellationToken cancellationToken);
    Task<IReadOnlyList<RemoteShipment>> GetShippingFulfillmentsAsync(string accessToken, string orderId, CancellationToken cancellationToken);
    /// <summary>Địa chỉ giao hàng đầy đủ của một đơn (getOrder) — đọc lúc mở Chi tiết đơn, không lưu DB.</summary>
    Task<RemoteShipTo?> GetOrderShipToAsync(string accessToken, string orderId, CancellationToken cancellationToken);
    Task<string?> GetItemImageByLegacyIdAsync(string accessToken, string legacyItemId, CancellationToken cancellationToken);
    /// <summary>Tên + ảnh listing (Browse) cho hội thoại chưa khớp được sản phẩm trong DB; null khi listing đã kết thúc/ẩn.</summary>
    Task<RemoteItemSummary?> GetItemSummaryByLegacyIdAsync(string accessToken, string legacyItemId, CancellationToken cancellationToken);
    Task<ConversationPage> GetConversationsAsync(string accessToken, string conversationType, string? offset, int limit, CancellationToken cancellationToken);
    Task<IReadOnlyList<RemoteMessage>> GetConversationMessagesAsync(string accessToken, string conversationId, string? conversationType, CancellationToken cancellationToken);
    Task SendMessageAsync(string accessToken, string conversationId, string messageText, CancellationToken cancellationToken);
    /// <summary>Mở hội thoại mới với người mua theo listing (send_message không có conversationId) — dùng khi chưa từng nhắn.</summary>
    Task StartConversationAsync(string accessToken, string otherPartyUsername, string listingId, string messageText, CancellationToken cancellationToken);
    Task<PayoutPage> GetPayoutsAsync(string accessToken, DateTimeOffset since, string? offset, int limit, CancellationToken cancellationToken);
    Task<TransactionPage> GetTransactionsAsync(string accessToken, DateTimeOffset since, string? offset, int limit, CancellationToken cancellationToken);
    Task<RemoteFundsSummary?> GetSellerFundsSummaryAsync(string accessToken, CancellationToken cancellationToken);
}

public interface IEbayWebhookVerifier
{
    bool TryValidateChallenge(string challengeCode, string endpoint, out string responseHash);
    Task<bool> IsAuthenticAsync(HttpRequest request, string body, CancellationToken cancellationToken);
}

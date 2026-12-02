namespace EbayManager.Api.Entities;

public class Listing
{
    public string? Title { get; set; }
    public string? Description { get; set; }
    public string? ImageOrderJson { get; set; }
    public int VariantSeed { get; set; }
    public string? VariantSource { get; set; }
    public DateTimeOffset? VariantGeneratedAt { get; set; }
    public Guid Id { get; set; }
    public Guid TeamId { get; set; }
    public Team Team { get; set; } = null!;
    public Guid ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public CatalogChannel Channel { get; set; } = CatalogChannel.Dropship;
    public Guid? ListingTemplateId { get; set; }
    public Guid EbayAccountId { get; set; }
    public EbayAccount EbayAccount { get; set; } = null!;
    public Guid CreatedByUserId { get; set; }
    public string MarketplaceId { get; set; } = "EBAY_US";
    public string CategoryId { get; set; } = string.Empty;
    public string Sku { get; set; } = string.Empty;
    public int Quantity { get; set; } = 1;
    public decimal Price { get; set; }
    public string Currency { get; set; } = "USD";
    public string ItemLocation { get; set; } = string.Empty;
    public string MerchantLocationKey { get; set; } = "default";
    public string FulfillmentPolicyId { get; set; } = string.Empty;
    public string PaymentPolicyId { get; set; } = string.Empty;
    public string ReturnPolicyId { get; set; } = string.Empty;
    public ListingStatus Status { get; set; } = ListingStatus.Draft;
    public string? EbayOfferId { get; set; }
    public string? EbayListingId { get; set; }
    public string? LastError { get; set; }
    public string? LastErrorCode { get; set; }
    public bool LastErrorRetryable { get; set; }
    public int AttemptCount { get; set; }
    public string CorrelationId { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? PublishedAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public Guid? EndedByUserId { get; set; }
    public DateTimeOffset? LastSyncedAt { get; set; }

    public ICollection<ListingOperationLog> Logs { get; set; } = new List<ListingOperationLog>();
}

namespace EbayManager.Api.Entities;

public class EbayCategoryAspectCache
{
    public string MarketplaceId { get; set; } = "EBAY_US";
    public string CategoryId { get; set; } = string.Empty;
    public string? CategoryTreeVersion { get; set; }
    public string PayloadJson { get; set; } = "{}";
    public DateTimeOffset FetchedAt { get; set; }
}

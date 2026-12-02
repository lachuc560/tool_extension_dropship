namespace EbayManager.Api.Entities;

public class ListingOperationLog
{
    public Guid Id { get; set; }
    public Guid ListingId { get; set; }
    public Listing Listing { get; set; } = null!;
    public Guid EbayAccountId { get; set; }
    public string Operation { get; set; } = string.Empty;
    public string CorrelationId { get; set; } = string.Empty;
    public int? HttpStatus { get; set; }
    public string? EbayErrorCode { get; set; }
    public string? EbayErrorDomain { get; set; }
    public string? Field { get; set; }
    public int Attempt { get; set; }
    public string? Message { get; set; }
    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CompletedAt { get; set; }
}

namespace EbayManager.Api.Entities;

public class ProductBulkJob
{
    public Guid Id { get; set; }
    public Guid TeamId { get; set; }
    public Guid RequestedByUserId { get; set; }
    public string Kind { get; set; } = "";
    public string Status { get; set; } = "Queued";
    public string ProductIdsJson { get; set; } = "[]";
    public string OptionsJson { get; set; } = "{}";
    public int Total { get; set; }
    public int Processed { get; set; }
    public int Changed { get; set; }
    public int Skipped { get; set; }
    public int Failed { get; set; }
    public int NeedsManual { get; set; }
    public string ResultJson { get; set; } = "[]";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public string? Error { get; set; }
}

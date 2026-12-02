namespace EbayManager.Api.Entities;

public class SyncCheckpoint
{
    public Guid Id { get; set; }
    public Guid EbayAccountId { get; set; }
    public string JobName { get; set; } = string.Empty;
    public DateTimeOffset? CursorTime { get; set; }
    public string? CursorToken { get; set; }
    public int ConsecutiveFailures { get; set; }
    public DateTimeOffset? FailureSequenceStartedAt { get; set; }
    public DateTimeOffset? LastFailedAt { get; set; }
    public DateTimeOffset? LastSucceededAt { get; set; }
    public string? LastError { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

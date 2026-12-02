namespace EbayManager.Api.Entities;

public class EbayAccountAssignment
{
    public Guid Id { get; set; }
    public Guid EbayAccountId { get; set; }
    public EbayAccount EbayAccount { get; set; } = null!;
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public DateTimeOffset AssignedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid AssignedByUserId { get; set; }
}

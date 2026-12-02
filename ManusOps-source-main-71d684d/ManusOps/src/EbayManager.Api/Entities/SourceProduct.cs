namespace EbayManager.Api.Entities;

public class SourceProduct
{
    public Guid Id { get; set; }
    public Guid TeamId { get; set; }
    public Team Team { get; set; } = null!;
    public Guid ImportedByUserId { get; set; }
    public CatalogChannel Channel { get; set; } = CatalogChannel.Dropship;
    public PodKind PodKind { get; set; } = PodKind.None;
    public string Source { get; set; } = string.Empty;
    public string SourceProductId { get; set; } = string.Empty;
    public string SourceUrl { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal Price { get; set; }
    public string Currency { get; set; } = "USD";
    public string ImagesJson { get; set; } = "[]";
    public string? VariantsJson { get; set; }
    public string? ItemSpecificsJson { get; set; }
    public string? RawJson { get; set; }
    public string Fingerprint { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid? ProductId { get; set; }
}

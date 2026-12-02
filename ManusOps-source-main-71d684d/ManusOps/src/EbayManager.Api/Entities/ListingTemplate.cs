namespace EbayManager.Api.Entities;

public class ListingTemplate
{
    public Guid Id { get; set; }
    public Guid TeamId { get; set; }
    public Team Team { get; set; } = null!;
    public Guid? CreatedByUserId { get; set; }
    public CatalogChannel Channel { get; set; } = CatalogChannel.Pod;
    public PodKind PodKind { get; set; } = PodKind.TShirt2D;
    public string Name { get; set; } = string.Empty;
    public string TitlePattern { get; set; } = "{{title}}";
    public string DescriptionPattern { get; set; } = "{{description}}";
    public string MarketplaceId { get; set; } = "EBAY_US";
    public string? DefaultCategoryId { get; set; }
    public string AspectsJson { get; set; } = "[]";
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

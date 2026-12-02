using EbayManager.Api.Entities;

namespace EbayManager.Api.Features.ListingTemplates;

public class ListingTemplateDto
{
    public Guid Id { get; set; }
    public Guid TeamId { get; set; }
    public string Channel { get; set; } = nameof(CatalogChannel.Pod);
    public string PodKind { get; set; } = "TShirt2D";
    public string Name { get; set; } = string.Empty;
    public string TitlePattern { get; set; } = "{{title}}";
    public string DescriptionPattern { get; set; } = "{{description}}";
    public string MarketplaceId { get; set; } = "EBAY_US";
    public string? DefaultCategoryId { get; set; }
    public List<ProductAspectDraft> Aspects { get; set; } = [];
    public bool IsActive { get; set; } = true;
    public DateTimeOffset UpdatedAt { get; set; }
}

public class ProductAspectDraft
{
    public string Name { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
}

public class SaveListingTemplateRequest
{
    public Guid? TeamId { get; set; }
    public string Channel { get; set; } = nameof(CatalogChannel.Pod);
    public string PodKind { get; set; } = "TShirt2D";
    public string Name { get; set; } = string.Empty;
    public string TitlePattern { get; set; } = "{{title}}";
    public string DescriptionPattern { get; set; } = "{{description}}";
    public string MarketplaceId { get; set; } = "EBAY_US";
    public string? DefaultCategoryId { get; set; }
    public List<ProductAspectDraft> Aspects { get; set; } = [];
    public bool IsActive { get; set; } = true;
}

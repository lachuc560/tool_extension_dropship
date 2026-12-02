namespace EbayManager.Api.Entities;

public class Product
{
    public Guid Id { get; set; }
    public Guid TeamId { get; set; }
    public Team Team { get; set; } = null!;
    public Guid? AssigneeUserId { get; set; }
    public User? AssigneeUser { get; set; }
    public string TagsJson { get; set; } = "[]";
    public Guid? SourceProductId { get; set; }
    public SourceProduct? SourceProduct { get; set; }
    public CatalogChannel Channel { get; set; } = CatalogChannel.Dropship;
    public PodKind PodKind { get; set; } = PodKind.None;
    public Guid? ListingTemplateId { get; set; }
    public ListingTemplate? ListingTemplate { get; set; }
    public string? CategoryId { get; set; }
    public string MarketplaceId { get; set; } = "EBAY_US";
    public string Sku { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal? CostPrice { get; set; }
    public decimal SalePrice { get; set; }
    public string Currency { get; set; } = "USD";
    public int Quantity { get; set; } = 1;
    public ProductStatus Status { get; set; } = ProductStatus.Draft;
    public bool HasUserEdits { get; set; }
    public ProcessingStatus ImageProcessingStatus { get; set; } = ProcessingStatus.Pending;
    public ProcessingStatus AiProcessingStatus { get; set; } = ProcessingStatus.Pending;
    public string? ImageProcessingError { get; set; }
    public string? AiProcessingError { get; set; }
    public string? AiSuggestedTitle { get; set; }
    public string? AiSuggestedDescription { get; set; }
    public string? AiSuggestedAspectsJson { get; set; }
    public string? AiWarningsJson { get; set; }
    public string? AiSuggestionSource { get; set; }
    public DateTimeOffset? AiSuggestedAt { get; set; }
    public DateTimeOffset? AiAppliedAt { get; set; }
    /// <summary>AI Studio: 3 phương án title gần nhất (JSON AiTitlesDto) — đề xuất, chưa lưu vào Title.</summary>
    public string? AiTitleOptionsJson { get; set; }
    /// <summary>AI Studio: bản nháp mô tả có cấu trúc (JSON AiDescriptionDraftDto) — đề xuất, chưa lưu vào Description.</summary>
    public string? AiDescriptionDraftJson { get; set; }
    public DateTimeOffset? ContentReviewedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<ProductImage> Images { get; set; } = new List<ProductImage>();
    public ICollection<ProductAspect> Aspects { get; set; } = new List<ProductAspect>();
}

using EbayManager.Api.Entities;

namespace EbayManager.Api.Features.Products;

public class ProductImageDto
{
    public Guid Id { get; set; }
    public string Url { get; set; } = string.Empty;
    public string? OriginalUrl { get; set; }
    public string Processing { get; set; } = "Original";
    public int SortOrder { get; set; }
}

public class ProductAspectDto
{
    public string Name { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public string Source { get; set; } = "user";
    public int SortOrder { get; set; }
}

public class ProductTagDto
{
    public string Tag { get; set; } = string.Empty;
    public int Count { get; set; }
}

public class ProductDto
{
    public string? CategoryId { get; set; }
    public string MarketplaceId { get; set; } = "EBAY_US";
    public Guid? AssigneeUserId { get; set; }
    public string? AssigneeName { get; set; }
    public List<string> Tags { get; set; } = [];
    public Guid Id { get; set; }
    public Guid TeamId { get; set; }
    public Guid? SourceProductId { get; set; }
    public string? Source { get; set; }
    public string? SourceUrl { get; set; }
    public string? SourceFingerprint { get; set; }
    public Guid? ImportedByUserId { get; set; }
    public DateTimeOffset? ImportedAt { get; set; }
    public string Channel { get; set; } = nameof(CatalogChannel.Dropship);
    public string PodKind { get; set; } = "None";
    public Guid? ListingTemplateId { get; set; }
    public string Sku { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal? CostPrice { get; set; }
    public decimal SalePrice { get; set; }
    public string Currency { get; set; } = "USD";
    public int Quantity { get; set; }
    public string Status { get; set; } = nameof(ProductStatus.Draft);
    public bool HasUserEdits { get; set; }
    public string ImageProcessingStatus { get; set; } = nameof(ProcessingStatus.Pending);
    public string AiProcessingStatus { get; set; } = nameof(ProcessingStatus.Pending);
    public string EnrichmentStatus { get; set; } = "Processing";
    public string? ImageProcessingError { get; set; }
    public string? AiProcessingError { get; set; }
    public string? AiSuggestedTitle { get; set; }
    public string? AiSuggestedDescription { get; set; }
    public Dictionary<string, string> AiSuggestedAspects { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> AiWarnings { get; set; } = [];
    public string? AiSuggestionSource { get; set; }
    public DateTimeOffset? AiSuggestedAt { get; set; }
    public DateTimeOffset? AiAppliedAt { get; set; }
    public DateTimeOffset? ContentReviewedAt { get; set; }
    public bool CanCreateListing { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public List<ProductImageDto> Images { get; set; } = [];
    public List<ProductAspectDto> Aspects { get; set; } = [];
}

public class SaveProductRequest
{
    // Null giữ danh mục đã chọn vì client cũ chưa gửi hai trường này.
    public string? CategoryId { get; set; }
    public string? MarketplaceId { get; set; }
    // Null giữ dữ liệu để client cũ không vô tình xóa phân loại khi lưu nội dung.
    public Guid? AssigneeUserId { get; set; }
    public List<string>? Tags { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Sku { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal? CostPrice { get; set; }
    public decimal SalePrice { get; set; }
    public string Currency { get; set; } = "USD";
    public int Quantity { get; set; } = 1;
    public string Status { get; set; } = nameof(ProductStatus.Draft);
    public string? Channel { get; set; }
    public string? PodKind { get; set; }
    public Guid? ListingTemplateId { get; set; }
    public List<string> ImageUrls { get; set; } = [];
    public List<ProductAspectDto> Aspects { get; set; } = [];
}

public class ApplyTemplateRequest
{
    public Guid TemplateId { get; set; }
}

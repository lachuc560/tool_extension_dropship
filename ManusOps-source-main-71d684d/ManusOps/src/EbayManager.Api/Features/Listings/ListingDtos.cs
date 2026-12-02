using EbayManager.Api.Entities;
using EbayManager.Api.Common.Text;

namespace EbayManager.Api.Features.Listings;

public class ListingDto
{
    public string? Title { get; set; }
    public string? Description { get; set; }
    public IReadOnlyList<Guid>? ImageOrder { get; set; }
    public int VariantSeed { get; set; }
    public string? VariantSource { get; set; }
    public string EffectiveTitle { get; set; } = string.Empty;
    public string? EffectiveDescription { get; set; }
    public IReadOnlyList<string> EffectiveImageUrls { get; set; } = [];
    public double? TitleDiffPercent { get; set; }
    public double? DescriptionDiffPercent { get; set; }
    public string? ListingStyleHint { get; set; }
    public string? VariantWarning { get; set; }
    public Guid Id { get; set; }
    public Guid TeamId { get; set; }
    public Guid ProductId { get; set; }
    public string Channel { get; set; } = nameof(CatalogChannel.Dropship);
    public Guid? ListingTemplateId { get; set; }
    public Guid EbayAccountId { get; set; }
    public string? StoreName { get; set; }
    public string ProductTitle { get; set; } = string.Empty;
    public string? ProductImageUrl { get; set; }
    public string MarketplaceId { get; set; } = "EBAY_US";
    public string CategoryId { get; set; } = string.Empty;
    public string Sku { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal Price { get; set; }
    public string Currency { get; set; } = "USD";
    public string ItemLocation { get; set; } = string.Empty;
    public string MerchantLocationKey { get; set; } = "default";
    public string FulfillmentPolicyId { get; set; } = string.Empty;
    public string PaymentPolicyId { get; set; } = string.Empty;
    public string ReturnPolicyId { get; set; } = string.Empty;
    public string Status { get; set; } = nameof(ListingStatus.Draft);
    public string? EbayOfferId { get; set; }
    public string? EbayListingId { get; set; }
    public string? LastError { get; set; }
    public string? LastErrorCode { get; set; }
    public bool LastErrorRetryable { get; set; }
    public int AttemptCount { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public DateTimeOffset? LastSyncedAt { get; set; }
    public List<ListingLogDto> Logs { get; set; } = [];

    public static ListingDto From(Listing listing, bool includeLogs = false) => new()
    {
        Title = listing.Title,
        Description = listing.Description,
        ImageOrder = ListingContent.ImageOrder(listing),
        VariantSeed = listing.VariantSeed,
        VariantSource = listing.VariantSource,
        EffectiveTitle = ListingContent.EffectiveTitle(listing),
        EffectiveDescription = ListingContent.EffectiveDescription(listing),
        EffectiveImageUrls = ListingContent.EffectiveImages(listing).Select(i => i.Url).ToList(),
        TitleDiffPercent = listing.Title is null ? null : 100 - TextSimilarity.WordOverlapPercent(listing.Title, listing.Product.Title),
        DescriptionDiffPercent = listing.Description is null ? null : 100 - TextSimilarity.WordOverlapPercent(listing.Description, listing.Product.Description),
        ListingStyleHint = listing.EbayAccount?.ListingStyleHint,
        Id = listing.Id,
        TeamId = listing.TeamId,
        ProductId = listing.ProductId,
        Channel = listing.Channel.ToString(),
        ListingTemplateId = listing.ListingTemplateId,
        EbayAccountId = listing.EbayAccountId,
        StoreName = listing.EbayAccount?.StoreName ?? listing.EbayAccount?.Username,
        ProductTitle = listing.Product?.Title ?? string.Empty,
        ProductImageUrl = listing.Product?.Images?.OrderBy(image => image.SortOrder).Select(image => image.Url).FirstOrDefault(),
        MarketplaceId = listing.MarketplaceId,
        CategoryId = listing.CategoryId,
        Sku = listing.Sku,
        Quantity = listing.Quantity,
        Price = listing.Price,
        Currency = listing.Currency,
        ItemLocation = listing.ItemLocation,
        MerchantLocationKey = listing.MerchantLocationKey,
        FulfillmentPolicyId = listing.FulfillmentPolicyId,
        PaymentPolicyId = listing.PaymentPolicyId,
        ReturnPolicyId = listing.ReturnPolicyId,
        Status = listing.Status.ToString(),
        EbayOfferId = listing.EbayOfferId,
        EbayListingId = listing.EbayListingId,
        LastError = listing.LastError,
        LastErrorCode = listing.LastErrorCode,
        LastErrorRetryable = listing.LastErrorRetryable,
        AttemptCount = listing.AttemptCount,
        CreatedAt = listing.CreatedAt,
        UpdatedAt = listing.UpdatedAt,
        PublishedAt = listing.PublishedAt,
        EndedAt = listing.EndedAt,
        LastSyncedAt = listing.LastSyncedAt,
        Logs = includeLogs
            ? listing.Logs.OrderByDescending(l => l.StartedAt).Take(20).Select(ListingLogDto.From).ToList()
            : []
    };
}

public class ListingLogDto
{
    public string Operation { get; set; } = string.Empty;
    public int? HttpStatus { get; set; }
    public string? EbayErrorCode { get; set; }
    public string? Field { get; set; }
    public int Attempt { get; set; }
    public string? Message { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }

    public static ListingLogDto From(ListingOperationLog log) => new()
    {
        Operation = log.Operation,
        HttpStatus = log.HttpStatus,
        EbayErrorCode = log.EbayErrorCode,
        Field = log.Field,
        Attempt = log.Attempt,
        Message = log.Message,
        StartedAt = log.StartedAt,
        CompletedAt = log.CompletedAt
    };
}

public class CreateListingRequest
{
    public string VariantMode { get; set; } = "none";
    public Guid ProductId { get; set; }
    public Guid EbayAccountId { get; set; }
    public string MarketplaceId { get; set; } = "EBAY_US";
    public string CategoryId { get; set; } = string.Empty;
    public string? Sku { get; set; }
    public int? Quantity { get; set; }
    public decimal? Price { get; set; }
    public string? Currency { get; set; }
    public string ItemLocation { get; set; } = string.Empty;
    public string MerchantLocationKey { get; set; } = "default";
    public string FulfillmentPolicyId { get; set; } = string.Empty;
    public string PaymentPolicyId { get; set; } = string.Empty;
    public string ReturnPolicyId { get; set; } = string.Empty;
}

public class BulkListingTarget
{
    public string PriceMode { get; set; } = "Product";
    public decimal? PriceValue { get; set; }
    public int? Quantity { get; set; }
    public string? CategoryId { get; set; }
    public string? MarketplaceId { get; set; }
    public Guid EbayAccountId { get; set; }
    public string ItemLocation { get; set; } = string.Empty;
    public string MerchantLocationKey { get; set; } = "default";
    public string FulfillmentPolicyId { get; set; } = string.Empty;
    public string PaymentPolicyId { get; set; } = string.Empty;
    public string ReturnPolicyId { get; set; } = string.Empty;
}

public class BulkCreateListingsRequest
{
    public string VariantMode { get; set; } = "none";
    public List<Guid> ProductIds { get; set; } = [];
    public List<BulkListingTarget> Targets { get; set; } = [];
    public string MarketplaceId { get; set; } = "EBAY_US";
    /// <summary>Rỗng → dùng defaultCategoryId của template gắn với từng product.</summary>
    public string CategoryId { get; set; } = string.Empty;
}

public class BulkCreateResultItem
{
    public string? VariantTitle { get; set; }
    public string? VariantSource { get; set; }
    public string? VariantWarning { get; set; }
    public decimal? Price { get; set; }
    public int? Quantity { get; set; }
    public string? Currency { get; set; }
    public string? CategoryId { get; set; }
    public Guid ProductId { get; set; }
    public Guid EbayAccountId { get; set; }
    public string? StoreName { get; set; }
    public string Sku { get; set; } = string.Empty;
    /// <summary>Created | SkippedDuplicate | Error</summary>
    public string Outcome { get; set; } = "Created";
    public Guid? ListingId { get; set; }
    public string? Message { get; set; }
}

public class BulkCreateListingsResponse
{
    public int Created { get; set; }
    public int Skipped { get; set; }
    public int Failed { get; set; }
    public List<BulkCreateResultItem> Items { get; set; } = [];
}

public class ListingIdsRequest
{
    public List<Guid> ListingIds { get; set; } = [];
}

/// <summary>Kết quả kiểm tra một listing trước khi đăng: sẵn sàng hay còn thiếu gì (không gọi eBay để đăng).</summary>
public class ListingCheckItem
{
    public Guid ListingId { get; set; }
    public string Sku { get; set; } = string.Empty;
    public string? StoreName { get; set; }
    public string Status { get; set; } = nameof(ListingStatus.Draft);
    public bool Ready { get; set; }
    public Dictionary<string, string[]> Errors { get; set; } = new();
}

public class ListingCheckResponse
{
    public int Ready { get; set; }
    public int NotReady { get; set; }
    public List<ListingCheckItem> Items { get; set; } = [];
}

public class BulkPublishResultItem
{
    public Guid ListingId { get; set; }
    public string Sku { get; set; } = string.Empty;
    public string? StoreName { get; set; }
    /// <summary>Queued | Skipped | Error</summary>
    public string Outcome { get; set; } = "Queued";
    public string? Message { get; set; }
    public Dictionary<string, string[]> Errors { get; set; } = new();
}

public class BulkPublishResponse
{
    public int Queued { get; set; }
    public int Skipped { get; set; }
    public int Failed { get; set; }
    public List<BulkPublishResultItem> Items { get; set; } = [];
}

public class BulkDeleteListingsResponse
{
    public int Deleted { get; set; }
    public int Skipped { get; set; }
}

public class ReviseListingRequest
{
    public decimal? Price { get; set; }
    public int? Quantity { get; set; }
    public string? ItemLocation { get; set; }
    public string? FulfillmentPolicyId { get; set; }
    public string? PaymentPolicyId { get; set; }
    public string? ReturnPolicyId { get; set; }
}

public class ListingPrecheckTarget
{
    public Guid EbayAccountId { get; set; }
    public string? CategoryId { get; set; }
    public string? MarketplaceId { get; set; }
}

public class ListingPrecheckRequest
{
    public string MarketplaceId { get; set; } = "EBAY_US";
    public string CategoryId { get; set; } = string.Empty;
    // Giữ danh sách ID cho client cũ; cấu hình shop giúp cảnh báo đúng danh mục sẽ dùng khi tạo nháp.
    public List<ListingPrecheckTarget> Targets { get; set; } = [];
    public List<Guid> ProductIds { get; set; } = [];
    public List<Guid> EbayAccountIds { get; set; } = [];
}

public class ListingPrecheckItem
{
    public Guid ProductId { get; set; }
    public Guid EbayAccountId { get; set; }
    public string Outcome { get; set; } = "Ok";
    public string[] MissingAspects { get; set; } = [];
    public string[] Warnings { get; set; } = [];
}

public class UpdateListingContentRequest
{
    public string? Title { get; set; }
    public string? Description { get; set; }
    public List<Guid>? ImageOrder { get; set; }
}
public class ListingVariantRequest
{
    public int? Seed { get; set; }
}

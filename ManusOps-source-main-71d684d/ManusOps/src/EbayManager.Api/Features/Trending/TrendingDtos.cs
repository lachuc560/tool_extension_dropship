namespace EbayManager.Api.Features.Trending;

public record TrendingItemDto(
    Guid Id,
    string Supplier,
    string? SupplierItemId,
    string? SupplierUrl,
    string? SupplierTitle,
    decimal? SupplierPrice,
    string? SupplierImageUrl,
    string EbayItemId,
    string EbayUrl,
    string? EbayTitle,
    decimal? EbayPrice,
    string? EbayImageUrl,
    string? EbaySeller,
    int? Sales,
    int? SalesWindowDays,
    int? TotalSold,
    int? Competition,
    decimal? Profit,
    decimal? RoiPercent,
    decimal? SellThroughPercent,
    decimal? SuccessRatePercent,
    bool IsFire,
    string Origin,
    long? OriginRef,
    string? OriginName,
    DateTimeOffset FirstSeenAt,
    DateTimeOffset LastSeenAt,
    int TimesSeen,
    string Status,
    DateTimeOffset? StatusChangedAt,
    Guid? SourceProductId,
    int? Score,
    int? PreviousSales,
    int? Sales7d,
    bool Rising,
    string? Upc,
    Guid? ResearchKeywordId,
    string? OriginKeyword,
    string? ProposedByAgent,
    string? ProposalReason,
    string? EvidenceJson,
    string? SupplierFoundBy,
    decimal? SupplierRating,
    int? SupplierReviews,
    DateTimeOffset? ReviewedAt,
    bool? SupplierPrime,
    bool? SupplierInStock,
    DateTimeOffset? SupplierCheckedAt,
    DateTimeOffset? SupplierPriceAt,
    decimal? SupplierPreviousPrice,
    bool ImportQueued = false);

public record TrendingCountsDto(int New, int Shortlisted, int Imported, int Dismissed, int Proposed);

public record TrendingSupplierCountDto(string Supplier, int Count);

public record TrendingPageDto(
    IReadOnlyList<TrendingItemDto> Items,
    int Total,
    int Page,
    int PageSize,
    TrendingCountsDto Counts,
    IReadOnlyList<TrendingSupplierCountDto> Suppliers);

public record TrendingQuery(
    string? Supplier,
    string? Status,
    string? Origin,
    string? Search,
    int? MinSales,
    decimal? MinProfit,
    decimal? MinRoi,
    decimal? MinPrice,
    decimal? MaxPrice,
    string? Sort,
    string? Dir,
    int Page = 1,
    int PageSize = 50,
    Guid? KeywordId = null,
    int? MinScore = null,
    bool? Rising = null,
    string? Seller = null);

public record UpdateTrendingStatusRequest(string? Status);

public record BulkTrendingStatusRequest(IReadOnlyList<Guid>? Ids, string? Status);

public record BulkTrendingStatusResult(int Updated, int Skipped);

public record ZikFiltersDto(string Name, int SaleRange, decimal PriceFrom, decimal PriceTo, int SalesFrom, int CompetitionFrom, int NumberOfProducts);

public record ZikSettingsDto(bool Enabled, int EveryDays, int Reserve, ZikFiltersDto Filters);

public record ZikScanDto(long ZikScanId, string Name, string Supplier, int ItemFound, int ItemsPulled, DateTimeOffset ZikCreatedAt, bool StartedByApp);

public record ZikStatusDto(
    bool Configured,
    bool Connected,
    string? LoginError,
    bool LoginBlocked,
    DateTimeOffset? LastLoginAt,
    DateTimeOffset? SessionYieldUntil,
    DateTimeOffset? SessionTakenAt,
    DateTimeOffset? LastSyncAt,
    string? LastSyncError,
    string? LastSyncErrorCode,
    ZikSyncResult? LastSyncStats,
    int? ScansLeft,
    int? ScanLimit,
    DateTimeOffset? LimitsCheckedAt,
    ZikSettingsDto Settings,
    DateTimeOffset? LastAutoScanAt,
    DateTimeOffset? NextAutoScanAt,
    IReadOnlyList<ZikScanDto> RecentScans,
    bool CanManage,
    bool CanEditSettings,
    bool CanReview);

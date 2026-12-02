namespace EbayManager.Api.Features.Trending.Research;

public record ResearchKeywordDto(
    Guid Id,
    string Keyword,
    string Source,
    string? SourceDetail,
    string? Reason,
    string Status,
    int Priority,
    DateTimeOffset NextRunAt,
    DateTimeOffset? LastRunAt,
    int RunCount,
    string? LastError,
    int? ZikSales,
    int? ZikPreviousSales,
    int? ZikListingsWithSales,
    int? ZikListingsReturned,
    long? ZikTotalListings,
    decimal? ZikAveragePrice,
    int? ZikSellers,
    int? ZikAmazonDropshipListings,
    DateTimeOffset? TerapeakAt,
    int? TerapeakSold,
    int? TerapeakPreviousSold,
    decimal? TerapeakSellThroughPercent,
    int? TerapeakSellers,
    decimal? TerapeakAveragePrice,
    decimal? TerapeakPriceChangePercent,
    decimal? TerapeakRevenue,
    int? TerapeakActiveListings,
    int? Score,
    int? PreviousScore,
    string Heat,
    DateTimeOffset? HotSince,
    bool Rising,
    DateTimeOffset CreatedAt,
    string? CreatedByAgent);

public record ResearchKeywordCountsDto(int Hot, int Warm, int Cold, int New, int Paused, int Rejected, int Proposed);

public record ResearchKeywordPageDto(IReadOnlyList<ResearchKeywordDto> Items, int Total, int Page, int PageSize, ResearchKeywordCountsDto Counts);

public record ResearchKeywordQuery(
    string? Status,
    string? Heat,
    string? Source,
    string? Search,
    int? MinScore,
    bool? Rising,
    string? Sort,
    string? Dir,
    int Page = 1,
    int PageSize = 50);

public record ResearchRunDto(
    DateTimeOffset RanAt,
    string Source,
    int? Sales,
    int? ListingsWithSales,
    int? ListingsReturned,
    long? TotalListings,
    int? Sellers,
    decimal? AveragePrice,
    decimal? SellThroughPercent,
    decimal? Revenue,
    int? Score,
    int ItemsSaved,
    string? ReportedBy);

public record ResearchKeywordDetailDto(ResearchKeywordDto Keyword, IReadOnlyList<ResearchRunDto> Runs, IReadOnlyList<TrendingItemDto> TopItems, string? OpenTask);

public record ResearchSellerDto(
    Guid Id,
    string SellerName,
    string Source,
    string? SourceDetail,
    string Status,
    DateTimeOffset NextRunAt,
    DateTimeOffset? LastRunAt,
    int RunCount,
    string? LastError,
    int? ActiveListings,
    decimal? SellThroughPercent,
    int? QuantitySold,
    int? PreviousQuantitySold,
    decimal? TotalEarnings,
    decimal? AveragePrice,
    long? Feedback,
    string? CountryCode,
    bool IsAmazonDropship,
    bool IsWalmartDropship,
    bool IsAliDropship,
    int? Score,
    string Heat,
    int ItemCount,
    DateTimeOffset CreatedAt);

public record ResearchSellerPageDto(IReadOnlyList<ResearchSellerDto> Items, int Total, int Page, int PageSize);

public record ResearchEngineDto(
    bool Configured,
    bool Enabled,
    int IntervalSeconds,
    int DailyCap,
    int CallsToday,
    DateTimeOffset? LastCallAt,
    DateTimeOffset? PausedUntil,
    DateTimeOffset? YieldUntil,
    string? LastError,
    DateTimeOffset? SourcesRefreshedAt,
    DateTimeOffset? CatalogHarvestedAt,
    int DueKeywords,
    int DueSellers);

public record ResearchKpisDto(
    int Keywords,
    int HotKeywords,
    int NewHotThisWeek,
    int ScannedToday,
    int Products,
    int ProductsThisWeek,
    int Sellers,
    int TerapeakToday,
    int TasksQueued,
    int ProposalsWaiting);

public record ResearchEventDto(string Name, DateOnly? Date, int Keywords, int HotKeywords, IReadOnlyList<ResearchKeywordDto> Top);

public record ResearchDayDto(DateOnly Day, int KeywordRuns, int SellerRuns, int TerapeakRuns, int ItemsCreated, int HotKeywords);

/// <summary>Product Explorer + tìm hàng Amazon (CatalogRunner) hôm nay.</summary>
public record ResearchCatalogDto(
    bool ExplorerEnabled,
    string? ExplorerError,
    bool SweepRunning,
    DateTimeOffset? SweepFinishedAt,
    int CategoryIndex,
    int CategoryCount,
    string? CurrentCategory,
    int CallsToday,
    int ExplorerPagesToday,
    int ExplorerItemsToday,
    int AmazonCheckedToday,
    int AmazonFoundToday,
    int AmazonQueue,
    int PricesUpdatedToday,
    int PriceQueue,
    int DailyCap = 30_000,
    int RatePerMinute = 20,
    int RateMax = 40,
    DateTimeOffset? RateCooldownUntil = null,
    int WalmartFoundToday = 0,
    int WalmartQueue = 0);

public record ResearchOverviewDto(
    ResearchEngineDto Engine,
    ResearchCatalogDto Catalog,
    ResearchKpisDto Kpis,
    IReadOnlyList<ResearchKeywordDto> TopKeywords,
    IReadOnlyList<TrendingItemDto> TopProducts,
    IReadOnlyList<ResearchKeywordDto> RisingKeywords,
    IReadOnlyList<TrendingItemDto> RisingProducts,
    IReadOnlyList<ResearchEventDto> Events,
    IReadOnlyList<ResearchSellerDto> TopSellers,
    IReadOnlyList<ResearchDayDto> Days,
    bool CanReview,
    bool CanManage);

public record ResearchSettingsDto(
    bool Enabled,
    int IntervalSeconds,
    int DailyCap,
    int MinItemSales,
    decimal MinPrice,
    decimal MaxPrice,
    bool AgentKeywordsNeedReview,
    bool ExplorerEnabled = true,
    int CatalogDailyCap = 30_000,
    int ZikRateMax = 40);

public record AddResearchTextRequest(string? Text, string? Reason);

public record ResearchStatusRequest(IReadOnlyList<Guid>? Ids, string? Status);

public record ResearchRunNowRequest(bool Terapeak = false);

public record ReviewRequest(IReadOnlyList<Guid>? Ids, bool Approve);

public record ReviewResult(int Updated, int Skipped);

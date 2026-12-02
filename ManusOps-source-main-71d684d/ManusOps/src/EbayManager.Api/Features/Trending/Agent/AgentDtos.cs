using System.Text.Json;

namespace EbayManager.Api.Features.Trending.Agent;

public record AgentKeywordInput(string? Keyword, string? Niche, string? Reason);

public record AgentKeywordsRequest(IReadOnlyList<AgentKeywordInput>? Keywords);

public record AgentSellerInput(string? Seller, string? Reason);

public record AgentSellersRequest(IReadOnlyList<AgentSellerInput>? Sellers);

public record AgentProductInput(
    string? EbayItemId,
    string? EbayTitle,
    decimal? EbayPrice,
    int? EbaySold,
    int? EbaySoldWindowDays,
    string? EbayImageUrl,
    string? EbaySeller,
    string? Supplier,
    string? Asin,
    string? SupplierUrl,
    string? SupplierTitle,
    decimal? SupplierPrice,
    string? SupplierImageUrl,
    decimal? Rating,
    int? Reviews,
    string? Keyword,
    string? Reason,
    JsonElement? Evidence);

public record AgentProductsRequest(IReadOnlyList<AgentProductInput>? Products);

public record AgentRowError(int Index, string Message);

public record AgentProposeResult(int Created, int Merged, int Existing, int Invalid, IReadOnlyList<AgentRowError> Errors);

public record AgentClaimRequest(IReadOnlyList<string>? Types, int Limit = 10);

public record AgentTaskDto(Guid Id, string Type, int Priority, DateTimeOffset? LeaseUntil, int Attempts, JsonElement Payload);

public record AgentTaskResultRequest(Research.TerapeakResultInput? Terapeak, Research.AmazonMatchInput? Amazon, Research.ImportResultInput? Import = null);

public record AgentFailRequest(string? Error, bool Retryable = true);

/// <summary>Một việc nội bộ (Support / Fulfillment / Tài nguyên) để app nội bộ Manuswork hiện cho đúng người; chỉ đọc.</summary>
public record AgentWorkTaskRow(
    Guid Id,
    string Title,
    string Type,
    string Department,
    string Priority,
    string Status,
    DateTimeOffset? Deadline,
    string? Reference,
    string? AssigneeEmail,
    string? AssigneeName,
    string? CreatedByName,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? CompletedAt);

public record AgentMeDto(
    string Name,
    string Kind,
    int KeywordsToday,
    int KeywordDailyCap,
    int ProductsToday,
    int ProductDailyCap,
    int TasksDoneToday,
    bool KeywordsNeedReview,
    IReadOnlyDictionary<string, int> QueuedTasks);

public record AgentKeywordRow(
    string Keyword,
    string Source,
    string Status,
    string Heat,
    int? Score,
    int? ZikSales,
    int? TerapeakSold,
    decimal? SellThroughPercent,
    decimal? AveragePrice,
    int? Sellers,
    DateTimeOffset? LastRunAt,
    bool Rising);

public record AgentProductRow(
    string EbayItemId,
    string? EbayTitle,
    decimal? EbayPrice,
    string Supplier,
    string? SupplierItemId,
    decimal? SupplierPrice,
    int? Sales,
    int? Score,
    string Status,
    string Origin,
    string? Keyword,
    string? ProposedByAgent,
    DateTimeOffset? StatusChangedAt,
    DateTimeOffset LastSeenAt);

public record AgentKeyDto(
    Guid Id,
    string Name,
    string KeyPrefix,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastUsedAt,
    string? OwnerName,
    int TasksDoneToday,
    int TasksLeased,
    int KeywordsToday,
    int ProductsToday,
    string Kind = "Agent");

public record AgentTaskRowDto(
    Guid Id,
    string Type,
    string Status,
    string? Subject,
    DateTimeOffset CreatedAt,
    string? LeasedBy,
    DateTimeOffset? CompletedAt,
    int Attempts,
    string? Error);

public record AgentOverviewDto(
    IReadOnlyList<AgentKeyDto> Keys,
    int TerapeakQueued,
    int AmazonQueued,
    int Leased,
    int DoneToday,
    int FailedToday,
    IReadOnlyList<AgentTaskRowDto> RecentTasks,
    string GuideUrl,
    int ImportQueued = 0);

public record CreateAgentKeyRequest(string? Name, string? Kind = null);

public record CreatedAgentKeyDto(Guid Id, string Name, string KeyPrefix, string ApiKey, DateTimeOffset CreatedAt);

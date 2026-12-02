namespace EbayManager.Api.Features.AiStudio;

public record AiKeywordDto(string Keyword, int? Score, string Heat);

public record AiTitleOptionDto(string Title, int Length, string? Angle, IReadOnlyList<string> KeywordsUsed, IReadOnlyList<string> KeywordsMissing);

public record AiTitlesDto(
    IReadOnlyList<AiTitleOptionDto> Options,
    IReadOnlyList<AiKeywordDto> Keywords,
    IReadOnlyList<string> Warnings,
    string Provider,
    string Model,
    DateTimeOffset At);

public record AiSpecDto(string Name, string Value);

public record AiDescriptionDraftDto(
    string Intro,
    IReadOnlyList<string> Features,
    IReadOnlyList<string> Package,
    IReadOnlyList<AiSpecDto> Specs,
    string Html,
    IReadOnlyList<string> Warnings,
    string Provider,
    string Model,
    DateTimeOffset At);

public record AiStudioProductRowDto(
    Guid Id,
    string Sku,
    string Title,
    string? ImageUrl,
    bool HasTitleOptions,
    bool HasDescriptionDraft,
    DateTimeOffset? AiAppliedAt,
    DateTimeOffset UpdatedAt);

public record AiStudioProductPageDto(IReadOnlyList<AiStudioProductRowDto> Items, int Total, int Page, int PageSize);

public record AiStudioImageDto(Guid Id, string Url, string Processing, int SortOrder);

public record AiStudioProductDto(
    Guid Id,
    string Sku,
    string Title,
    string? Description,
    IReadOnlyList<string> Images,
    string? SourceTitle,
    string? SourceUrl,
    IReadOnlyList<AiSpecDto> Specs,
    bool HasUserEdits,
    DateTimeOffset? AiAppliedAt,
    AiTitlesDto? Titles,
    AiDescriptionDraftDto? DescriptionDraft,
    IReadOnlyList<AiStudioImageDto>? Photos = null);

public record AiDescriptionInput(string? Intro, IReadOnlyList<string>? Features, IReadOnlyList<string>? Package);

public record AiStudioApplyRequest(string? Title, AiDescriptionInput? Description);

/// <summary>KeySource: "app" (dán trong Cài đặt AI) / "env" (.env máy chủ) / null. Không bao giờ chứa khóa.</summary>
public record AiProviderDto(string Id, string Label, bool HasKey, string DefaultModel, string KeyCommand, string? KeySource = null, DateTimeOffset? KeySavedAt = null,
    bool CanSaveKey = false);

public record SaveAiKeyRequest(string? ApiKey);

public record SaveAiKeyResultDto(AiStudioSettingsDto Settings, string Check);

public record AiStudioSettingsDto(
    string Provider,
    string? Model,
    string EffectiveModel,
    int DailyLimit,
    int UsedToday,
    IReadOnlyList<AiProviderDto> Providers,
    bool CanManage);

public record UpdateAiStudioSettingsRequest(string? Provider, string? Model, int DailyLimit);

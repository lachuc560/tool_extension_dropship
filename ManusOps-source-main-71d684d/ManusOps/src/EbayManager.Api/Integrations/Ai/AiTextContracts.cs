namespace EbayManager.Api.Integrations.Ai;

public class AiDescriptionSuggestion
{
    public string Description { get; set; } = string.Empty;
    public List<string> Warnings { get; set; } = [];
    public string Source { get; set; } = "heuristic";
}

public class AiAspectSuggestion
{
    public Dictionary<string, string> Suggestions { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> Warnings { get; set; } = [];
    public string Source { get; set; } = "heuristic";
}

public class AiSeoSuggestion
{
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public List<string> Warnings { get; set; } = [];
    public string Source { get; set; } = "heuristic";
}

public class AiProductContext
{
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public IReadOnlyList<string> AspectHints { get; set; } = [];
    public IReadOnlyList<string> RequiredAspects { get; set; } = [];
    public IReadOnlyList<string> RecommendedAspects { get; set; } = [];
}

public class AiChatTurn
{
    /// <summary>"Inbound" = khách nhắn, "Outbound" = shop trả lời.</summary>
    public string Direction { get; set; } = "Inbound";
    public string Body { get; set; } = string.Empty;
}

public class AiReplyContext
{
    public string? StoreName { get; set; }
    public string BuyerUsername { get; set; } = string.Empty;
    public string? ItemId { get; set; }
    /// <summary>Tên sản phẩm của listing đang hỏi (nếu tra được) — để AI trả lời đúng sản phẩm.</summary>
    public string? ItemTitle { get; set; }
    public IReadOnlyList<AiChatTurn> RecentMessages { get; set; } = [];
}

public class AiReplySuggestion
{
    public string Reply { get; set; } = string.Empty;
    public string Source { get; set; } = "heuristic";
}

public interface IAiTextClient
{
    Task<AiVariantSuggestion> SuggestListingVariantAsync(AiVariantContext context, CancellationToken cancellationToken);
    Task<AiDescriptionSuggestion> SuggestDescriptionAsync(AiProductContext context, CancellationToken cancellationToken);
    Task<AiAspectSuggestion> SuggestAspectsAsync(AiProductContext context, CancellationToken cancellationToken);
    Task<AiSeoSuggestion> SuggestSeoAsync(AiProductContext context, CancellationToken cancellationToken);
    Task<AiReplySuggestion> SuggestReplyAsync(AiReplyContext context, CancellationToken cancellationToken);

    /// <summary>
    /// Gọi thẳng model đang chọn (JSON mode) với lời dặn + dữ liệu của AI Studio. Trả null khi chưa có khóa AI
    /// (không có bản heuristic cho việc này — AI Studio báo người dùng nhập khóa).
    /// </summary>
    Task<System.Text.Json.JsonElement?> CompleteJsonAsync(string system, string user, double temperature, CancellationToken cancellationToken);
}

public class AiVariantContext
{
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public IReadOnlyList<string> AspectHints { get; set; } = [];
    public IReadOnlyList<string> UsedTitles { get; set; } = [];
    public int Seed { get; set; }
    public string? StyleHint { get; set; }
    public string MarketplaceId { get; set; } = "EBAY_US";
}

public class AiVariantSuggestion
{
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public List<string> Warnings { get; set; } = [];
    public string Source { get; set; } = "heuristic";
    public int Seed { get; set; }
    public double TitleDiffPercent { get; set; }
    public double DescriptionDiffPercent { get; set; }
    public IReadOnlyList<string> UsedTitles { get; set; } = [];
    public string Label { get; set; } = "Đề xuất — chưa lưu";
}

using EbayManager.Api.Integrations.Ai;

namespace EbayManager.Api.Tests;

public class FakeAiTextClient : IAiTextClient
{
    /// <summary>Trả lời giả cho AI Studio theo (lời dặn, dữ liệu); null = chưa có khóa AI.</summary>
    public Func<string, string, System.Text.Json.JsonElement?>? JsonHandler { get; set; }
    public List<(string System, string User)> JsonCalls { get; } = [];
    public Task<System.Text.Json.JsonElement?> CompleteJsonAsync(string system, string user, double temperature, CancellationToken cancellationToken)
    {
        lock (JsonCalls) JsonCalls.Add((system, user));
        return Task.FromResult(JsonHandler?.Invoke(system, user));
    }

    public Func<AiVariantContext, CancellationToken, Task<AiVariantSuggestion>>? VariantHandler { get; set; }
    public int VariantCalls { get; set; }
    public AiVariantContext? LastVariantContext { get; private set; }
    public bool FailVariant { get; set; }
    public Task<AiVariantSuggestion> SuggestListingVariantAsync(AiVariantContext context, CancellationToken cancellationToken)
    {
        VariantCalls++;
        LastVariantContext = context;
        if (FailVariant) throw new InvalidOperationException("Test variant failure");
        if (VariantHandler is not null) return VariantHandler(context, cancellationToken);
        var titles = new[] { "Acme Kitchen Tool", "Steel Daily Accessory", "Widget Black Large" };
        return Task.FromResult(new AiVariantSuggestion { Title = titles[(int)((uint)context.Seed % 3)], Description = Description, Source = "ai", Seed = context.Seed });
    }

    public int DescriptionCalls { get; set; }
    public int AspectCalls { get; set; }
    public AiProductContext? LastAspectContext { get; private set; }
    public int SeoCalls { get; set; }
    public string Description { get; set; } = "Suggested English description without contact info.";
    public string SeoTitle { get; set; } = "Acme Steel Widget for Daily Kitchen Use";
    public Dictionary<string, string> Aspects { get; set; } = new()
    {
        ["Brand"] = "Acme",
        ["Type"] = "Widget"
    };

    public Task<AiDescriptionSuggestion> SuggestDescriptionAsync(AiProductContext context, CancellationToken cancellationToken)
    {
        DescriptionCalls++;
        return Task.FromResult(new AiDescriptionSuggestion
        {
            Description = Description,
            Source = "fake"
        });
    }

    public Task<AiAspectSuggestion> SuggestAspectsAsync(AiProductContext context, CancellationToken cancellationToken)
    {
        AspectCalls++;
        LastAspectContext = context;
        return Task.FromResult(new AiAspectSuggestion
        {
            Suggestions = Aspects,
            Source = "fake"
        });
    }

    public int ReplyCalls { get; set; }
    public string Reply { get; set; } = "Hi, thanks for reaching out. We are checking and will follow up soon.";
    public Task<AiReplySuggestion> SuggestReplyAsync(AiReplyContext context, CancellationToken cancellationToken)
    {
        ReplyCalls++;
        return Task.FromResult(new AiReplySuggestion { Reply = Reply, Source = "fake" });
    }

    public Task<AiSeoSuggestion> SuggestSeoAsync(AiProductContext context, CancellationToken cancellationToken)
    {
        SeoCalls++;
        return Task.FromResult(new AiSeoSuggestion
        {
            Title = SeoTitle,
            Description = Description,
            Source = "fake"
        });
    }
}

/// <summary>Dịch vụ AI giả cho AI Studio: mặc định "đã có khóa DeepSeek"; đặt Target = null để giả chưa nhập khóa.</summary>
public class FakeAiTextTargets : IAiTextTargets
{
    public static readonly AiTextTarget DeepSeek = new("DeepSeek", "https://api.deepseek.com/chat/completions", "deepseek-chat", "test-key");
    public AiTextTarget? Target { get; set; } = DeepSeek;
    public Task<AiTextTarget?> ResolveAsync(CancellationToken cancellationToken) => Task.FromResult(Target);
}

/// <summary>Kiểm khóa AI giả: mặc định "hợp lệ"; ghi lại khóa nhận được để test chắc khóa không lọt ra đâu khác.</summary>
public class FakeAiKeyVerifier : IAiKeyVerifier
{
    public AiKeyCheck Result { get; set; } = AiKeyCheck.Valid;
    public List<(string Provider, string Key)> Calls { get; } = [];
    public Task<AiKeyCheck> CheckAsync(string provider, string apiKey, CancellationToken cancellationToken)
    {
        Calls.Add((provider, apiKey));
        return Task.FromResult(Result);
    }
}

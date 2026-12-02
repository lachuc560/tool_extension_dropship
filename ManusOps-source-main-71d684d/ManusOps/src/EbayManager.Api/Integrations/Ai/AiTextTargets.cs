using EbayManager.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Integrations.Ai;

/// <summary>Dịch vụ AI viết chữ đã chọn, đủ để gọi API chat/completions (OpenAI-compatible).</summary>
public record AiTextTarget(string Provider, string Endpoint, string Model, string ApiKey);

/// <summary>Các dịch vụ chọn được trong AI Studio; khóa đọc từ .env theo tên biến.</summary>
public static class AiProviders
{
    public const string DeepSeek = "DeepSeek";
    public const string OpenAI = "OpenAI";
    public const string Custom = "Custom";
    public static readonly string[] All = [DeepSeek, OpenAI, Custom];

    public static string Label(string provider) => provider switch
    {
        DeepSeek => "DeepSeek",
        OpenAI => "OpenAI",
        _ => "Tùy chỉnh"
    };

    public static string KeyVariable(string provider) => provider switch
    {
        DeepSeek => "DEEPSEEK_API_KEY",
        OpenAI => "OPENAI_API_KEY",
        _ => "AI_API_KEY"
    };

    public static string DefaultModel(string provider, IConfiguration configuration) => provider switch
    {
        DeepSeek => "deepseek-chat",
        OpenAI => "gpt-4o-mini",
        _ => configuration["AI_MODEL"] ?? "gpt-4o-mini"
    };

    public static string? Endpoint(string provider, IConfiguration configuration) => provider switch
    {
        DeepSeek => "https://api.deepseek.com/chat/completions",
        OpenAI => "https://api.openai.com/v1/chat/completions",
        _ => configuration["AI_TEXT_ENDPOINT"] ?? configuration["AI_ENDPOINT"]
    };

    /// <summary>Khóa dán trong app (thư mục keys/, mã hóa) trước, rồi khóa trong .env.</summary>
    public static string? Key(string provider, IConfiguration configuration, IAiKeyStore? keys) =>
        keys?.Get(provider) is { Length: > 0 } saved ? saved : configuration[KeyVariable(provider)];

    /// <summary>"app" (dán trong Cài đặt AI), "env" (.env trên máy chủ) hoặc null.</summary>
    public static string? KeySource(string provider, IConfiguration configuration, IAiKeyStore? keys) =>
        keys?.Get(provider) is { Length: > 0 } ? "app" : !string.IsNullOrWhiteSpace(configuration[KeyVariable(provider)]) ? "env" : null;

    public static bool HasKey(string provider, IConfiguration configuration, IAiKeyStore? keys = null) =>
        !string.IsNullOrWhiteSpace(Key(provider, configuration, keys)) && !string.IsNullOrWhiteSpace(Endpoint(provider, configuration));

    /// <summary>Lệnh Minsu chạy trên Mac để nhập khóa (không dán khóa vào chat).</summary>
    public static string SetKeyCommand(string provider) => provider switch
    {
        DeepSeek => "./scripts/set-ai-key.sh deepseek",
        OpenAI => "./scripts/set-ai-key.sh openai",
        _ => "AI_API_KEY + AI_TEXT_ENDPOINT trong .env của máy chủ"
    };

    public static AiTextTarget? Resolve(string provider, string? model, IConfiguration configuration, IAiKeyStore? keys = null)
    {
        var key = Key(provider, configuration, keys);
        var endpoint = Endpoint(provider, configuration);
        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(endpoint)) return null;
        return new AiTextTarget(provider, endpoint, string.IsNullOrWhiteSpace(model) ? DefaultModel(provider, configuration) : model.Trim(), key);
    }
}

public interface IAiTextTargets
{
    /// <summary>Dịch vụ đang chọn + khóa; null khi dịch vụ đó chưa có khóa trong .env.</summary>
    Task<AiTextTarget?> ResolveAsync(CancellationToken cancellationToken);
}

/// <summary>Chỉ đọc AI_* trong cấu hình (cách cũ, trước AI Studio) — dùng khi dựng HttpAiTextClient không qua DI (test).</summary>
public class ConfigAiTextTargets(IConfiguration configuration) : IAiTextTargets
{
    public Task<AiTextTarget?> ResolveAsync(CancellationToken cancellationToken) =>
        Task.FromResult(AiProviders.Resolve(AiProviders.Custom, null, configuration));
}

/// <summary>Dịch vụ chọn trong AI Studio (bảng AiStudioSettings, mặc định DeepSeek) + khóa dán trong app hoặc trong .env.</summary>
public class DbAiTextTargets(AppDbContext db, IConfiguration configuration, IAiKeyStore? keys = null) : IAiTextTargets
{
    public async Task<AiTextTarget?> ResolveAsync(CancellationToken cancellationToken)
    {
        var settings = await db.AiStudioSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        return AiProviders.Resolve(settings?.TextProvider ?? DefaultProvider(configuration, keys), settings?.TextModel, configuration, keys);
    }

    /// <summary>Chưa lưu cài đặt: DeepSeek (Minsu chọn), trừ khi chỉ có cấu hình AI_* cũ thì giữ nó.</summary>
    public static string DefaultProvider(IConfiguration configuration, IAiKeyStore? keys = null) =>
        !AiProviders.HasKey(AiProviders.DeepSeek, configuration, keys) && AiProviders.HasKey(AiProviders.Custom, configuration, keys) ? AiProviders.Custom : AiProviders.DeepSeek;
}

public static class AiStudioSettingsAccess
{
    /// <summary>Dòng cài đặt duy nhất (tạo khi chưa có, mặc định theo khóa đang có trong .env).</summary>
    public static async Task<Entities.AiStudioSettings> GetAiStudioSettingsAsync(this AppDbContext db, IConfiguration configuration, CancellationToken cancellationToken,
        IAiKeyStore? keys = null)
    {
        var row = await db.AiStudioSettings.FirstOrDefaultAsync(x => x.Id == Entities.AiStudioSettings.SingletonId, cancellationToken);
        if (row is not null) return row;
        row = new Entities.AiStudioSettings { Id = Entities.AiStudioSettings.SingletonId, TextProvider = DbAiTextTargets.DefaultProvider(configuration, keys) };
        db.AiStudioSettings.Add(row);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return row;
        }
        catch (DbUpdateException)
        {
            db.Entry(row).State = EntityState.Detached;
            return await db.AiStudioSettings.FirstAsync(x => x.Id == Entities.AiStudioSettings.SingletonId, cancellationToken);
        }
    }
}

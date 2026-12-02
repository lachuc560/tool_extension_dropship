using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using EbayManager.Api.Common.Security;

namespace EbayManager.Api.Integrations.Ai;

/// <summary>
/// Khóa API dịch vụ AI do quản trị dán trong AI Studio → Cài đặt AI. Lưu MÃ HÓA (ITokenProtector) trong thư mục keys/ của máy chủ
/// (cùng chỗ khóa mã hóa token, không vào DB, không đi theo deploy). Không bao giờ trả khóa ra API hay ghi log.
/// Khóa dán trong app được dùng trước khóa trong .env cùng dịch vụ.
/// </summary>
public interface IAiKeyStore
{
    string? Get(string provider);
    DateTimeOffset? SavedAt(string provider);
    void Set(string provider, string apiKey, DateTimeOffset now);
    bool Remove(string provider);
}

public class FileAiKeyStore : IAiKeyStore
{
    private sealed record Entry(string Cipher, DateTimeOffset SavedAt);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly object _lock = new();
    private readonly ITokenProtector _protector;
    private readonly string _path;
    private readonly ILogger<FileAiKeyStore> _logger;
    private Dictionary<string, Entry>? _entries;

    public FileAiKeyStore(ITokenProtector protector, string path, ILogger<FileAiKeyStore> logger)
    {
        _protector = protector;
        _path = path;
        _logger = logger;
    }

    /// <summary>AI_KEYS_PATH, hoặc cạnh khóa mã hóa token (TOKEN_ENCRYPTION_KEY_PATH, /app/keys trên VPS), hoặc keys/ của ứng dụng.</summary>
    public static string ResolvePath(IConfiguration configuration, IHostEnvironment environment)
    {
        if (!string.IsNullOrWhiteSpace(configuration["AI_KEYS_PATH"])) return Path.GetFullPath(configuration["AI_KEYS_PATH"]!);
        var tokenKey = configuration["TOKEN_ENCRYPTION_KEY_PATH"];
        var directory = !string.IsNullOrWhiteSpace(tokenKey)
            ? Path.GetDirectoryName(Path.GetFullPath(tokenKey))!
            : Path.Combine(environment.ContentRootPath, "keys");
        return Path.Combine(directory, "ai-keys.json");
    }

    public string? Get(string provider)
    {
        lock (_lock)
        {
            if (!Load().TryGetValue(provider, out var entry)) return null;
            try
            {
                return _protector.Unprotect(entry.Cipher);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                _logger.LogWarning("Không giải mã được khóa AI đã lưu cho {Provider} (khóa mã hóa đổi?) — bỏ qua, dùng .env.", provider);
                return null;
            }
        }
    }

    public DateTimeOffset? SavedAt(string provider)
    {
        lock (_lock) return Load().TryGetValue(provider, out var entry) ? entry.SavedAt : null;
    }

    public void Set(string provider, string apiKey, DateTimeOffset now)
    {
        lock (_lock)
        {
            var entries = new Dictionary<string, Entry>(Load(), StringComparer.OrdinalIgnoreCase) { [provider] = new Entry(_protector.Protect(apiKey), now) };
            Write(entries);
            _entries = entries;
        }
    }

    public bool Remove(string provider)
    {
        lock (_lock)
        {
            var entries = new Dictionary<string, Entry>(Load(), StringComparer.OrdinalIgnoreCase);
            if (!entries.Remove(provider)) return false;
            Write(entries);
            _entries = entries;
            return true;
        }
    }

    private Dictionary<string, Entry> Load()
    {
        if (_entries is not null) return _entries;
        try
        {
            _entries = File.Exists(_path)
                ? new Dictionary<string, Entry>(JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(_path), Json) ?? [], StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            _logger.LogWarning("Không đọc được tệp khóa AI ({Error}) — coi như chưa có khóa dán trong app.", ex.GetType().Name);
            _entries = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        }

        return _entries;
    }

    /// <summary>Ghi tệp tạm rồi đổi tên (không để tệp dở), quyền 600 trên Linux / macOS.</summary>
    private void Write(Dictionary<string, Entry> entries)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temp = _path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(entries, Json));
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(temp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        File.Move(temp, _path, overwrite: true);
    }
}

public enum AiKeyCheck
{
    Valid,
    Rejected,
    Unknown
}

public interface IAiKeyVerifier
{
    /// <summary>Gọi thử dịch vụ (GET /models) bằng khóa vừa dán: Valid / Rejected (401, 403) / Unknown (mạng, dịch vụ tùy chỉnh).</summary>
    Task<AiKeyCheck> CheckAsync(string provider, string apiKey, CancellationToken cancellationToken);
}

public class HttpAiKeyVerifier(HttpClient http) : IAiKeyVerifier
{
    public async Task<AiKeyCheck> CheckAsync(string provider, string apiKey, CancellationToken cancellationToken)
    {
        var url = provider switch
        {
            AiProviders.DeepSeek => "https://api.deepseek.com/models",
            AiProviders.OpenAI => "https://api.openai.com/v1/models",
            _ => null
        };
        if (url is null) return AiKeyCheck.Unknown;
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            if (response.IsSuccessStatusCode) return AiKeyCheck.Valid;
            return response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden ? AiKeyCheck.Rejected : AiKeyCheck.Unknown;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return AiKeyCheck.Unknown;
        }
    }
}

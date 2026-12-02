using System.Security.Cryptography;
using System.Text;

namespace EbayManager.Api.Features.CsvStudio;

public sealed class CsvStudioOptions
{
    public const string HttpClientName = "CsvStudio";
    public const string InternalSecretHeader = "X-CsvStudio-Internal-Secret";
    public const string RoleHeader = "X-CsvStudio-Role";
    public const string UserHeader = "X-CsvStudio-User";
    public const string OwnerHeader = "X-CsvStudio-Owner";
    public const string TeamHeader = "X-CsvStudio-Team";
    public const string ScopeHeader = "X-CsvStudio-Scope";
    public const string VerifiedKeyNameHeader = "X-CsvStudio-Verified-Key-Name-B64";
    public const string AiKeyHeader = "X-CsvStudio-Ai-Key";
    public const string AiModelHeader = "X-CsvStudio-Ai-Model";
    public const string AiBaseUrlHeader = "X-CsvStudio-Ai-Base-Url";
    public const string InternalSecretContext = "csv-studio-internal-bridge";

    public string BaseUrl { get; set; } = "http://127.0.0.1:8790";
    public string InternalSecret { get; set; } = string.Empty;

    /// <summary>Dẫn xuất secret nội bộ từ JWT_SECRET (cùng công thức với tools/csv-studio/scripts/studio-server.mjs).</summary>
    public static string DeriveInternalSecret(string? jwtSecret)
    {
        if (string.IsNullOrWhiteSpace(jwtSecret)) return string.Empty;
        var key = Encoding.UTF8.GetBytes(jwtSecret.Trim());
        var payload = Encoding.UTF8.GetBytes(InternalSecretContext);
        return Convert.ToHexStringLower(HMACSHA256.HashData(key, payload));
    }
}

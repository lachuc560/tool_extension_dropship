using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using EbayManager.Api.Common.Logging;
using Microsoft.Extensions.Options;

namespace EbayManager.Api.Integrations.Ebay;

public interface IEbayNotificationPublicKeyClient
{
    Task<string?> GetPublicKeyPemAsync(string kid, CancellationToken cancellationToken);
}

public class EbayNotificationPublicKeyClient : IEbayNotificationPublicKeyClient
{
    /// <summary>
    /// Khoá công khai của eBay theo kid — bất biến với mỗi kid nên cache vô hạn,
    /// chỉ chặn trần để kid rác không làm phình bộ nhớ.
    /// </summary>
    private static readonly ConcurrentDictionary<string, string> KeyCache = new();
    private const int MaxCachedKeys = 32;

    /// <summary>Chỉ dùng trong test để bắt đầu từ cache rỗng.</summary>
    internal static void ClearCache() => KeyCache.Clear();

    internal static int CachedKeyCount => KeyCache.Count;

    private readonly HttpClient _http;
    private readonly IEbayAuthClient _auth;
    private readonly EbayAuthOptions _options;
    private readonly ILogger<EbayNotificationPublicKeyClient> _logger;

    public EbayNotificationPublicKeyClient(
        HttpClient http,
        IEbayAuthClient auth,
        IOptions<EbayAuthOptions> options,
        ILogger<EbayNotificationPublicKeyClient> logger)
    {
        _http = http;
        _auth = auth;
        _options = options.Value;
        _logger = logger;
        _http.Timeout = TimeSpan.FromSeconds(20);
    }

    /// <param name="cancellationToken">
    /// CỐ TÌNH KHÔNG DÙNG cho lệnh gọi ra eBay. eBay ngắt kết nối rất sớm khi gửi
    /// notification, nếu truyền token của request xuống thì lệnh lấy khoá bị hủy giữa
    /// đường và cache không bao giờ có gì — lần eBay retry lại hủy tiếp, lặp vô hạn.
    /// Dùng timeout riêng để lần đầu vẫn nạp được khoá cho các lần sau.
    /// </param>
    public async Task<string?> GetPublicKeyPemAsync(string kid, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(kid))
        {
            return null;
        }

        if (KeyCache.TryGetValue(kid, out var cachedPem))
        {
            return cachedPem;
        }

        using var independent = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var fetchToken = independent.Token;

        try
        {
            var token = await _auth.GetApplicationTokenAsync(fetchToken);
            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                $"{_options.ApiBaseUrl}/commerce/notification/v1/public_key/{Uri.EscapeDataString(kid)}");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await _http.SendAsync(request, fetchToken);
            var raw = await response.Content.ReadAsStringAsync(fetchToken);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("eBay public key {Kid} failed {Status} {Body}", kid, (int)response.StatusCode, SensitiveDataRedactor.Redact(raw));
                return null;
            }

            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(raw) ? "{}" : raw);
            var key = doc.RootElement.TryGetProperty("key", out var keyEl) ? keyEl.GetString() : null;
            var pem = FormatPem(key);
            if (pem is not null && KeyCache.Count < MaxCachedKeys)
            {
                KeyCache[kid] = pem;
            }

            return pem;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not load eBay notification public key");
            return null;
        }
    }

    internal static string? FormatPem(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return null;
        }

        var trimmed = key.Replace("\\n", "\n").Trim();
        if (trimmed.Contains("BEGIN PUBLIC KEY", StringComparison.Ordinal))
        {
            return trimmed;
        }

        var builder = new StringBuilder();
        builder.AppendLine("-----BEGIN PUBLIC KEY-----");
        for (var i = 0; i < trimmed.Length; i += 64)
        {
            var length = Math.Min(64, trimmed.Length - i);
            builder.AppendLine(trimmed.Substring(i, length));
        }

        builder.Append("-----END PUBLIC KEY-----");
        return builder.ToString();
    }
}

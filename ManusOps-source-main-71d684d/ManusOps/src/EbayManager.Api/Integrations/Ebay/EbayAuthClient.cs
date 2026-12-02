using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using EbayManager.Api.Common.Logging;
using Microsoft.Extensions.Options;

namespace EbayManager.Api.Integrations.Ebay;

public class EbayAuthClient : IEbayAuthClient
{
    private readonly HttpClient _http;
    private readonly EbayAuthOptions _options;
    private readonly ILogger<EbayAuthClient> _logger;
    private readonly SemaphoreSlim _appTokenGate = new(1, 1);
    private string? _appToken;
    private DateTimeOffset _appTokenExpiresAt;

    public EbayAuthClient(HttpClient http, IOptions<EbayAuthOptions> options, ILogger<EbayAuthClient> logger)
    {
        _http = http;
        _options = options.Value;
        _logger = logger;
        _http.Timeout = TimeSpan.FromSeconds(20);
    }

    public Task<EbayTokenSet> ExchangeAuthorizationCodeAsync(string code, CancellationToken cancellationToken)
    {
        var form = new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = _options.RuName
        };
        return RequestTokenAsync(form, cancellationToken);
    }

    public Task<EbayTokenSet> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
    {
        var form = new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken,
            ["scope"] = _options.Scopes
        };
        return RequestTokenAsync(form, cancellationToken);
    }

    public async Task<EbaySellerIdentity> GetSellerIdentityAsync(string accessToken, CancellationToken cancellationToken)
    {
        var identity = await GetJsonAsync(
            $"{_options.IdentityBaseUrl}/commerce/identity/v1/user/",
            accessToken,
            cancellationToken);

        var userId = ReadString(identity, "userId") ?? ReadString(identity, "legacyUserId");
        var username = ReadString(identity, "username");
        if (string.IsNullOrWhiteSpace(userId))
        {
            throw new InvalidOperationException("eBay identity response did not include a user id.");
        }

        string? storeName = null;
        try
        {
            var store = await GetJsonAsync(
                $"{_options.ApiBaseUrl}/sell/stores/v1/store",
                accessToken,
                cancellationToken);
            storeName = ReadString(store, "name") ?? ReadString(store, "storeName");
        }
        catch (Exception ex)
        {
            _logger.LogInformation("Store name was not available from eBay Stores API: {Message}", ex.Message);
        }

        return new EbaySellerIdentity
        {
            UserId = userId,
            Username = username,
            StoreName = storeName ?? username
        };
    }

    public async Task<string> GetApplicationTokenAsync(CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(_appToken) && _appTokenExpiresAt > DateTimeOffset.UtcNow.AddMinutes(2))
        {
            return _appToken;
        }

        await _appTokenGate.WaitAsync(cancellationToken);
        try
        {
            if (!string.IsNullOrWhiteSpace(_appToken) && _appTokenExpiresAt > DateTimeOffset.UtcNow.AddMinutes(2))
            {
                return _appToken!;
            }

            var tokens = await RequestTokenAsync(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["scope"] = "https://api.ebay.com/oauth/api_scope"
            }, cancellationToken);
            _appToken = tokens.AccessToken;
            _appTokenExpiresAt = DateTimeOffset.UtcNow.AddSeconds(Math.Max(tokens.ExpiresIn - 60, 60));
            return _appToken;
        }
        finally
        {
            _appTokenGate.Release();
        }
    }

    private async Task<EbayTokenSet> RequestTokenAsync(
        Dictionary<string, string> form,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, _options.TokenUrl)
        {
            Content = new FormUrlEncodedContent(form)
        };
        var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_options.ClientId}:{_options.ClientSecret}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/x-www-form-urlencoded");

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new EbayAuthTransientException("eBay token endpoint không phản hồi.", ex);
        }

        using var _ = response;
        var raw = await response.Content.ReadAsStringAsync(cancellationToken);
        var safe = SensitiveDataRedactor.Redact(raw);

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning("eBay token request failed with {Status}. Body={Body}", (int)response.StatusCode, safe);
            if (raw.Contains("invalid_grant", StringComparison.OrdinalIgnoreCase)
                || raw.Contains("revoked", StringComparison.OrdinalIgnoreCase))
            {
                throw new EbayAuthRevokedException("eBay refresh token was revoked or is invalid.");
            }

            var status = (int)response.StatusCode;
            if (status is 429 or >= 500)
            {
                throw new EbayAuthTransientException($"eBay token endpoint trả {status}.");
            }

            throw new InvalidOperationException("Không đổi được token eBay. Kiểm tra Client ID, RuName và môi trường Sandbox.");
        }

        using var doc = JsonDocument.Parse(raw);
        var root = doc.RootElement;
        var accessToken = root.GetProperty("access_token").GetString();
        var refreshToken = root.TryGetProperty("refresh_token", out var refresh)
            ? refresh.GetString()
            : null;
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            throw new InvalidOperationException("eBay token response did not include access_token.");
        }

        return new EbayTokenSet
        {
            AccessToken = accessToken,
            RefreshToken = refreshToken ?? form.GetValueOrDefault("refresh_token") ?? string.Empty,
            ExpiresIn = root.TryGetProperty("expires_in", out var expires) ? expires.GetInt32() : 7200,
            RefreshTokenExpiresIn = root.TryGetProperty("refresh_token_expires_in", out var refreshExpires)
                ? refreshExpires.GetInt32()
                : null
        };
    }

    private async Task<JsonElement> GetJsonAsync(string url, string accessToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await _http.SendAsync(request, cancellationToken);
        var raw = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning("eBay GET {Url} failed with {Status}", url, (int)response.StatusCode);
            response.EnsureSuccessStatusCode();
        }

        using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(raw) ? "{}" : raw);
        return doc.RootElement.Clone();
    }

    private static string? ReadString(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }
}

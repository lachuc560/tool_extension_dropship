using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.ApiKeys;
using EbayManager.Api.Integrations.Ai;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace EbayManager.Api.Features.CsvStudio;

/// <summary>
/// Cầu nối tích hợp extension CSV Studio Crawler vào ManusOps:
/// - Extension gọi /api/ingest/* bằng khóa ManusOps (Bearer emk_live_...) hoặc khóa csvk_...
/// - Khi dùng khóa emk_live_..., dữ liệu crawl xong được tự động đồng bộ vào Kho sản phẩm Dropship.
/// - Tuyến web /api/csv-studio/* dùng chung JWT và phân quyền sẵn có của ManusOps.
/// </summary>
[ApiController]
public partial class CsvStudioController : ControllerBase
{
    public const long MaxProxyBodyBytes = 6_500_000;

    private static readonly (string Method, Regex Pattern)[] SellerRoutes =
    [
        ("GET", ExactBootstrap()),
        ("GET", ExactProducts()),
        ("GET", SingleProduct()),
        ("PUT", SingleProduct()),
        ("GET", ExactConfig()),
        ("GET", ExactCrawlErrors()),
        ("GET", ExactAiStatus()),
        ("POST", ExactAiGroup()),
        ("POST", ExactAiDraftCategories()),
        ("GET", ExactEbayStatus()),
        ("GET", EbayCategoryById()),
        ("GET", ExactEbayCategorySuggestions()),
        ("POST", ExactEbayResolveGroups()),
    ];

    private readonly IHttpClientFactory _httpFactory;
    private readonly CsvStudioOptions _options;
    private readonly CurrentUserService _currentUser;
    private readonly ApiKeyService _apiKeys;
    private readonly CsvStudioDropshipSyncService _dropshipSync;
    private readonly IAiTextTargets _aiTargets;
    private readonly IAiKeyStore _aiKeys;
    private readonly IConfiguration _configuration;
    private readonly ILogger<CsvStudioController> _logger;

    public CsvStudioController(
        IHttpClientFactory httpFactory,
        IOptions<CsvStudioOptions> options,
        CurrentUserService currentUser,
        ApiKeyService apiKeys,
        CsvStudioDropshipSyncService dropshipSync,
        IAiTextTargets aiTargets,
        IAiKeyStore aiKeys,
        IConfiguration configuration,
        ILogger<CsvStudioController> logger)
    {
        _httpFactory = httpFactory;
        _options = options.Value;
        _currentUser = currentUser;
        _apiKeys = apiKeys;
        _dropshipSync = dropshipSync;
        _aiTargets = aiTargets;
        _aiKeys = aiKeys;
        _configuration = configuration;
        _logger = logger;
    }

    public static bool IsAdmin(User actor) =>
        actor.Role is UserRole.SystemAdmin or UserRole.TeamAdmin;

    public static bool IsSellerAllowedRoute(string method, string normalizedSubpath)
    {
        var m = method.ToUpperInvariant();
        return SellerRoutes.Any(rule => rule.Method == m && rule.Pattern.IsMatch(normalizedSubpath));
    }

    [HttpGet("/api/csv-studio/session")]
    [Authorize]
    public async Task<IActionResult> Session(CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        var isAdmin = IsAdmin(actor);
        return Ok(new
        {
            ok = true,
            role = isAdmin ? "admin" : "seller",
            isAdmin,
            manOpsRole = actor.Role.ToString(),
            displayName = actor.DisplayName,
            email = actor.Email,
        });
    }

    [HttpGet("/api/csv-studio/health")]
    [Authorize]
    public async Task<IActionResult> Health(CancellationToken cancellationToken)
    {
        await _currentUser.GetRequiredAsync(cancellationToken);
        var client = _httpFactory.CreateClient(CsvStudioOptions.HttpClientName);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            using var response = await client.GetAsync(BuildUpstreamUri("/health", string.Empty), cts.Token);
            if (response.IsSuccessStatusCode)
            {
                return Ok(new { ok = true, service = "csv-studio" });
            }

            return StatusCode(503, new
            {
                ok = false,
                error = "csv_studio_unavailable",
                message = "Dịch vụ Tool lấy dữ liệu đang gặp lỗi.",
            });
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return StatusCode(503, new
            {
                ok = false,
                error = "csv_studio_unavailable",
                message = "Dịch vụ Tool lấy dữ liệu (CSV Studio) chưa chạy.",
            });
        }
    }

    [HttpPost("/api/csv-studio/sync-dropship")]
    [Authorize]
    public async Task<ActionResult<CsvStudioSyncSummary>> SyncDropship(
        [FromQuery] Guid? teamId,
        CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        var summary = await _dropshipSync.SyncAllFromStudioAsync(actor, teamId, cancellationToken);
        return Ok(summary);
    }

    [HttpGet("/api/csv-studio/{**subpath}")]
    [HttpPost("/api/csv-studio/{**subpath}")]
    [HttpPut("/api/csv-studio/{**subpath}")]
    [HttpDelete("/api/csv-studio/{**subpath}")]
    [Authorize]
    [RequestSizeLimit(MaxProxyBodyBytes)]
    public async Task<IActionResult> ProxyWeb(string? subpath, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        var clean = NormalizeSubpath(subpath);
        if (clean is null)
        {
            return BadRequest(new { error = "invalid_path", message = "Đường dẫn không hợp lệ." });
        }

        if (clean.Equals("ingest", StringComparison.OrdinalIgnoreCase)
            || clean.StartsWith("ingest/", StringComparison.OrdinalIgnoreCase))
        {
            return NotFound(new { error = "not_found" });
        }

        var isAdmin = IsAdmin(actor);
        if (!isAdmin && !IsSellerAllowedRoute(Request.Method, clean))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                error = "forbidden",
                message = "Tài khoản seller chỉ được kiểm tra dữ liệu và xuất CSV. Liên hệ quản trị viên nếu cần chỉnh sửa.",
            });
        }

        return await ForwardAsync(
            upstreamPath: $"/api/{clean}",
            queryString: Request.QueryString.Value ?? string.Empty,
            role: isAdmin ? "admin" : "seller",
            userLabel: actor.Email,
            forwardAuthorization: false,
            cancellationToken: cancellationToken,
            ownerUserId: actor.Id.ToString(),
            ownerTeamId: actor.TeamId?.ToString(),
            scope: actor.Role == UserRole.SystemAdmin ? "all" : actor.Role == UserRole.TeamAdmin ? "team" : "own");
    }

    [HttpGet("/api/ingest/ping")]
    [AllowAnonymous]
    [EnableRateLimiting("import")]
    public Task<IActionResult> IngestPing(CancellationToken cancellationToken) =>
        ForwardIngestAsync("/api/ingest/ping", cancellationToken);

    [HttpPost("/api/ingest/records")]
    [AllowAnonymous]
    [EnableRateLimiting("import")]
    [RequestSizeLimit(MaxProxyBodyBytes)]
    public Task<IActionResult> IngestRecords(CancellationToken cancellationToken) =>
        ForwardIngestAsync("/api/ingest/records", cancellationToken);

    [HttpPost("/api/ingest/extract-page")]
    [AllowAnonymous]
    [EnableRateLimiting("import")]
    [RequestSizeLimit(MaxProxyBodyBytes)]
    public Task<IActionResult> IngestExtractPage(CancellationToken cancellationToken) =>
        ForwardIngestAsync("/api/ingest/extract-page", cancellationToken);

    private async Task<IActionResult> ForwardIngestAsync(string upstreamPath, CancellationToken cancellationToken)
    {
        var token = ExtractIngestToken();
        if (!string.IsNullOrEmpty(token) && token.StartsWith("emk_live_", StringComparison.Ordinal))
        {
            ApiKeyAuthResult verified;
            try
            {
                verified = await _apiKeys.AuthenticateAsync(token, cancellationToken);
            }
            catch (AppException ex)
            {
                return StatusCode(ex.StatusCode, new
                {
                    error = string.IsNullOrWhiteSpace(ex.ErrorCode) ? "invalid_api_key" : ex.ErrorCode,
                    message = ex.Message,
                });
            }

            var display = string.IsNullOrWhiteSpace(verified.User.DisplayName)
                ? verified.Key.Name
                : $"{verified.Key.Name} ({verified.User.DisplayName})";

            return await ForwardAsync(
                upstreamPath: upstreamPath,
                queryString: string.Empty,
                role: null,
                userLabel: verified.User.Email,
                forwardAuthorization: false,
                cancellationToken: cancellationToken,
                verifiedKeyName: display,
                verifiedAuth: verified,
                ownerUserId: verified.User.Id.ToString(),
                ownerTeamId: verified.Key.TeamId.ToString());
        }

        return await ForwardAsync(
            upstreamPath: upstreamPath,
            queryString: string.Empty,
            role: null,
            userLabel: null,
            forwardAuthorization: true,
            cancellationToken: cancellationToken);
    }

    private string? ExtractIngestToken()
    {
        if (Request.Headers.TryGetValue("Authorization", out var authHeader))
        {
            var raw = authHeader.ToString().Trim();
            if (raw.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                return raw["Bearer ".Length..].Trim();
            }
        }

        if (Request.Headers.TryGetValue("X-Api-Key", out var apiKeyHeader))
        {
            return apiKeyHeader.ToString().Trim();
        }

        return null;
    }

    private async Task<IActionResult> ForwardAsync(
        string upstreamPath,
        string queryString,
        string? role,
        string? userLabel,
        bool forwardAuthorization,
        CancellationToken cancellationToken,
        string? verifiedKeyName = null,
        ApiKeyAuthResult? verifiedAuth = null,
        string? ownerUserId = null,
        string? ownerTeamId = null,
        string? scope = null)
    {
        var client = _httpFactory.CreateClient(CsvStudioOptions.HttpClientName);
        using var message = new HttpRequestMessage(new HttpMethod(Request.Method), BuildUpstreamUri(upstreamPath, queryString));
        message.Headers.TryAddWithoutValidation(CsvStudioOptions.InternalSecretHeader, _options.InternalSecret);
        if (!string.IsNullOrWhiteSpace(role))
        {
            message.Headers.TryAddWithoutValidation(CsvStudioOptions.RoleHeader, role);
        }

        if (!string.IsNullOrWhiteSpace(userLabel))
        {
            message.Headers.TryAddWithoutValidation(CsvStudioOptions.UserHeader, userLabel);
        }

        if (!string.IsNullOrWhiteSpace(ownerUserId))
        {
            message.Headers.TryAddWithoutValidation(CsvStudioOptions.OwnerHeader, ownerUserId);
        }

        if (!string.IsNullOrWhiteSpace(ownerTeamId))
        {
            message.Headers.TryAddWithoutValidation(CsvStudioOptions.TeamHeader, ownerTeamId);
        }

        if (!string.IsNullOrWhiteSpace(scope))
        {
            message.Headers.TryAddWithoutValidation(CsvStudioOptions.ScopeHeader, scope);
        }

        if (!string.IsNullOrWhiteSpace(verifiedKeyName))
        {
            var b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(verifiedKeyName));
            message.Headers.TryAddWithoutValidation(CsvStudioOptions.VerifiedKeyNameHeader, b64);
        }

        if (UsesAiBridge(upstreamPath))
        {
            var aiTarget = await ResolveAiTargetAsync(cancellationToken);
            if (aiTarget is not null)
            {
                message.Headers.TryAddWithoutValidation(CsvStudioOptions.AiKeyHeader, aiTarget.ApiKey);
                message.Headers.TryAddWithoutValidation(CsvStudioOptions.AiModelHeader, aiTarget.Model);
                message.Headers.TryAddWithoutValidation(CsvStudioOptions.AiBaseUrlHeader, aiTarget.Endpoint);
            }
        }

        if (forwardAuthorization && Request.Headers.TryGetValue("Authorization", out var authHeader))
        {
            message.Headers.TryAddWithoutValidation("Authorization", authHeader.ToString());
        }

        if (HttpMethods.IsPost(Request.Method) || HttpMethods.IsPut(Request.Method) || HttpMethods.IsPatch(Request.Method))
        {
            using var reader = new StreamReader(Request.Body, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
            var body = await reader.ReadToEndAsync(cancellationToken);
            if (body.Length > 0)
            {
                message.Content = new StringContent(body, Encoding.UTF8, "application/json");
            }
        }

        HttpResponseMessage upstream;
        try
        {
            upstream = await client.SendAsync(message, HttpCompletionOption.ResponseContentRead, cancellationToken);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return StatusCode((int)HttpStatusCode.GatewayTimeout, new
            {
                error = "csv_studio_timeout",
                message = "Dịch vụ Tool lấy dữ liệu phản hồi quá lâu. Thử lại sau.",
            });
        }
        catch (HttpRequestException)
        {
            return StatusCode((int)HttpStatusCode.ServiceUnavailable, new
            {
                error = "csv_studio_unavailable",
                message = "Dịch vụ Tool lấy dữ liệu (CSV Studio) chưa chạy.",
            });
        }

        using (upstream)
        {
            var payload = await upstream.Content.ReadAsStringAsync(cancellationToken);
            if ((int)upstream.StatusCode is >= 200 and < 300
                && verifiedAuth is not null
                && (upstreamPath.Equals("/api/ingest/extract-page", StringComparison.OrdinalIgnoreCase)
                    || upstreamPath.Equals("/api/ingest/records", StringComparison.OrdinalIgnoreCase)))
            {
                try
                {
                    var sync = await _dropshipSync.SyncFromIngestResponseAsync(
                        verifiedAuth.User,
                        verifiedAuth.Key.TeamId,
                        upstreamPath,
                        payload,
                        cancellationToken);
                    if (sync.PrimaryProductId is Guid primaryId)
                    {
                        payload = CsvStudioDropshipSyncService.InjectDropshipProductId(payload, primaryId);
                    }
                }
                catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
                {
                    _logger.LogWarning(ex, "Could not auto-sync CSV Studio ingest payload into Dropship products for team {TeamId}", verifiedAuth.Key.TeamId);
                }
            }

            Response.Headers.CacheControl = "no-store";
            return new ContentResult
            {
                StatusCode = (int)upstream.StatusCode,
                ContentType = "application/json; charset=utf-8",
                Content = string.IsNullOrEmpty(payload) ? "{}" : payload,
            };
        }
    }

    private static bool UsesAiBridge(string upstreamPath) =>
        upstreamPath.Equals("/api/ingest/extract-page", StringComparison.OrdinalIgnoreCase)
        || upstreamPath.StartsWith("/api/ai/", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Đồng bộ khóa AI đã lưu trong AI Studio (FileAiKeyStore / AiStudioSettings) sang cầu nối nội bộ CSV Studio.
    /// Ưu tiên dịch vụ đang chọn trong AI Studio; nếu dịch vụ mặc định chưa có khóa nhưng quản trị đã dán khóa
    /// OpenAI/DeepSeek/Custom trong AI Studio thì tự chọn khóa đã dán đó. Không bao giờ ghi log khóa.
    /// </summary>
    private async Task<AiTextTarget?> ResolveAiTargetAsync(CancellationToken cancellationToken)
    {
        var active = await _aiTargets.ResolveAsync(cancellationToken);
        if (active is not null && !string.IsNullOrWhiteSpace(_aiKeys.Get(active.Provider)))
        {
            return active;
        }

        // Ưu tiên khóa quản trị vừa dán trong AI Studio (FileAiKeyStore, mới nhất trước)
        // hơn khóa cũ trong .env của dịch vụ khác.
        var savedProvider = new[] { AiProviders.OpenAI, AiProviders.DeepSeek, AiProviders.Custom }
            .Where(p => !string.IsNullOrWhiteSpace(_aiKeys.Get(p)))
            .OrderByDescending(p => _aiKeys.SavedAt(p) ?? DateTimeOffset.MinValue)
            .FirstOrDefault();
        if (savedProvider is not null)
        {
            var resolved = AiProviders.Resolve(savedProvider, null, _configuration, _aiKeys);
            if (resolved is not null) return resolved;
        }

        return active;
    }

    private Uri BuildUpstreamUri(string path, string queryString)
    {
        var baseUrl = (_options.BaseUrl ?? "http://127.0.0.1:8790").TrimEnd('/');
        return new Uri($"{baseUrl}{path}{queryString}", UriKind.Absolute);
    }

    private static string? NormalizeSubpath(string? subpath)
    {
        if (string.IsNullOrWhiteSpace(subpath)) return null;
        var clean = subpath.Trim().Trim('/');
        if (clean.Length == 0 || clean.Contains('\\') || clean.Contains("..")) return null;
        if (clean.Any(char.IsControl)) return null;
        return clean;
    }

    [GeneratedRegex("^bootstrap$", RegexOptions.IgnoreCase)] private static partial Regex ExactBootstrap();
    [GeneratedRegex("^products$", RegexOptions.IgnoreCase)] private static partial Regex ExactProducts();
    [GeneratedRegex("^products/[^/]+$", RegexOptions.IgnoreCase)] private static partial Regex SingleProduct();
    [GeneratedRegex("^config$", RegexOptions.IgnoreCase)] private static partial Regex ExactConfig();
    [GeneratedRegex("^crawl-errors$", RegexOptions.IgnoreCase)] private static partial Regex ExactCrawlErrors();
    [GeneratedRegex("^ai/status$", RegexOptions.IgnoreCase)] private static partial Regex ExactAiStatus();
    [GeneratedRegex("^ai/group$", RegexOptions.IgnoreCase)] private static partial Regex ExactAiGroup();
    [GeneratedRegex("^ai/draft-categories$", RegexOptions.IgnoreCase)] private static partial Regex ExactAiDraftCategories();
    [GeneratedRegex("^ebay/status$", RegexOptions.IgnoreCase)] private static partial Regex ExactEbayStatus();
    [GeneratedRegex("^ebay/categories/[^/]+$", RegexOptions.IgnoreCase)] private static partial Regex EbayCategoryById();
    [GeneratedRegex("^ebay/category-suggestions$", RegexOptions.IgnoreCase)] private static partial Regex ExactEbayCategorySuggestions();
    [GeneratedRegex("^ebay/resolve-groups$", RegexOptions.IgnoreCase)] private static partial Regex ExactEbayResolveGroups();
}

using System.Text;
using System.Security.Cryptography;
using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Common.Cache;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Common.Security;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Integrations.Ebay;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EbayManager.Api.Features.EbayAccounts;

public class EbayAccountService
{
    public const string OAuthNonceCookie = "emk_oauth_nonce";
    private readonly IHttpContextAccessor _httpContextAccessor;
    public static readonly TimeSpan OAuthStateTtl = TimeSpan.FromMinutes(30);

    private readonly AppDbContext _db;
    private readonly IOauthStateStore _states;
    private readonly IEbayAuthClient _ebay;
    private readonly IEbaySellClient _sell;
    private readonly ITokenProtector _protector;
    private readonly EbayAuthOptions _options;
    private readonly IConfiguration _configuration;
    private readonly IBackgroundJobClient _jobs;
    private readonly ILogger<EbayAccountService> _logger;

    public EbayAccountService(
        AppDbContext db,
        IOauthStateStore states,
        IEbayAuthClient ebay,
        IEbaySellClient sell,
        ITokenProtector protector,
        IOptions<EbayAuthOptions> options,
        IConfiguration configuration,
        IHttpContextAccessor httpContextAccessor,
        IBackgroundJobClient jobs,
        ILogger<EbayAccountService> logger)
    {
        _jobs = jobs;
        _db = db;
        _states = states;
        _ebay = ebay;
        _sell = sell;
        _protector = protector;
        _options = options.Value;
        _configuration = configuration;
        _httpContextAccessor = httpContextAccessor;
        _logger = logger;

    }

    public async Task<IReadOnlyList<EbayAccountDto>> ListAsync(User actor, CancellationToken cancellationToken)
    {
        var accounts = await VisibleAccounts(actor)
            .AsNoTracking()
            .Include(a => a.Team)
            .Include(a => a.Assignments).ThenInclude(a => a.User)
            .Where(a => a.Status != EbayAccountStatus.Disconnected)
            .OrderBy(a => a.StoreName)
            .ThenBy(a => a.Username)
            .ToListAsync(cancellationToken);

        // UI-10: đếm listing + đơn 30 ngày cho bảng Stores — 2 query gộp, không N+1
        var ids = accounts.Select(a => a.Id).ToList();
        var listingCounts = await _db.Listings
            .Where(l => ids.Contains(l.EbayAccountId))
            .GroupBy(l => l.EbayAccountId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);
        var since = DateTimeOffset.UtcNow.AddDays(-30);
        var orderCounts = await _db.EbayOrders
            .Where(o => ids.Contains(o.EbayAccountId) && o.OrderDate >= since)
            .GroupBy(o => o.EbayAccountId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);

        // Sức khỏe từng job (orders/inbox/finance/listings) để trang Cửa hàng chỉ đúng job đang lỗi — không chỉ "LastError" chung.
        var checkpoints = await _db.SyncCheckpoints.AsNoTracking()
            .Where(c => ids.Contains(c.EbayAccountId))
            .ToListAsync(cancellationToken);
        var healthByAccount = checkpoints
            .GroupBy(c => c.EbayAccountId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<SyncHealthDto>)g.OrderBy(c => c.JobName).Select(SyncHealthDto.From).ToList());

        return accounts
            .Select(a => EbayAccountDto.From(
                a,
                listingCount: listingCounts.GetValueOrDefault(a.Id),
                orderCount30d: orderCounts.GetValueOrDefault(a.Id),
                syncHealth: healthByAccount.GetValueOrDefault(a.Id) ?? []))
            .ToList();
    }

    public async Task<EbayAccountDto> UpdateStyleHintAsync(User actor, Guid id, string? hint, CancellationToken cancellationToken)
    {
        var account = await LoadVisibleAsync(actor, id, cancellationToken, requireManage: true);
        var trimmed = string.IsNullOrWhiteSpace(hint) ? null : hint.Trim();
        if (trimmed is { Length: > 300 })
            throw new AppException(400, "Gợi ý phong cách tối đa 300 ký tự.", "validation_error",
                new Dictionary<string, string[]> { ["listingStyleHint"] = ["Tối đa 300 ký tự."] });
        account.ListingStyleHint = trimmed;
        _db.AuditLogs.Add(Audit(actor.Id, "ebay.listing_style_hint", account.Id));
        await _db.SaveChangesAsync(cancellationToken);
        return EbayAccountDto.From(account);
    }

    public async Task<EbayAccountDto> RenameAsync(User actor, Guid id, string? displayName, CancellationToken cancellationToken)
    {
        var account = await LoadVisibleAsync(actor, id, cancellationToken, requireManage: true);
        var trimmed = string.IsNullOrWhiteSpace(displayName) ? null : displayName.Trim();
        if (trimmed is { Length: > 120 })
        {
            throw new AppException(400, "Tên hiển thị tối đa 120 ký tự.", "validation_error",
                new Dictionary<string, string[]> { ["displayName"] = ["Tối đa 120 ký tự."] });
        }

        account.DisplayName = trimmed;
        _db.AuditLogs.Add(Audit(actor.Id, "ebay.rename", account.Id));
        await _db.SaveChangesAsync(cancellationToken);
        return EbayAccountDto.From(account);
    }

    public async Task<EbayAccountDto> GetAsync(User actor, Guid id, CancellationToken cancellationToken)
    {
        var account = await LoadVisibleAsync(actor, id, cancellationToken);
        return EbayAccountDto.From(account);
    }

    public async Task<EbayListingSetupDto> GetListingSetupAsync(
        User actor,
        Guid id,
        string? marketplaceId,
        CancellationToken cancellationToken)
    {
        var account = await LoadVisibleAsync(actor, id, cancellationToken);
        var market = string.IsNullOrWhiteSpace(marketplaceId) ? "EBAY_US" : marketplaceId.Trim().ToUpperInvariant();
        try
        {
            var token = await GetValidAccessTokenAsync(account, cancellationToken);
            var setup = await _sell.GetListingSetupAsync(token, market, cancellationToken);
            return EbayListingSetupDto.From(setup);
        }
        catch (EbaySellException ex)
        {
            throw new AppException(
                502,
                "Không lấy được policy/location từ eBay. Kiểm tra store còn Active, rồi tạo business policy trên Seller Hub Sandbox.",
                "ebay_listing_setup_failed",
                new Dictionary<string, string[]> { ["ebayAccountId"] = [ex.Message] });
        }
    }

    public async Task<EbayListingSetupDto> BootstrapSandboxListingSetupAsync(
        User actor,
        Guid id,
        string? marketplaceId,
        CancellationToken cancellationToken)
    {
        var account = await LoadVisibleAsync(actor, id, cancellationToken, requireManage: true);
        if (!string.Equals(account.Environment, "Sandbox", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(_options.ResolvedEnvironment, "Sandbox", StringComparison.OrdinalIgnoreCase))
        {
            throw new AppException(400, "Chỉ hỗ trợ khởi tạo policy mặc định trên cửa hàng eBay Sandbox.", "sandbox_only");
        }

        var market = string.IsNullOrWhiteSpace(marketplaceId) ? "EBAY_US" : marketplaceId.Trim().ToUpperInvariant();
        try
        {
            var token = await GetValidAccessTokenAsync(account, cancellationToken);
            var setup = await _sell.BootstrapSandboxListingSetupAsync(token, market, cancellationToken);
            return EbayListingSetupDto.From(setup);
        }
        catch (EbaySellException ex)
        {
            throw new AppException(
                502,
                $"Không khởi tạo được policy/location trên eBay Sandbox: {ex.Message}",
                "ebay_sandbox_setup_failed",
                new Dictionary<string, string[]> { ["ebayAccountId"] = [ex.Message] });
        }
    }

    /// <summary>Gợi ý danh mục lá từ tiêu đề/từ khóa qua Taxonomy API, dùng token của cửa hàng được chọn.</summary>
    public async Task<IReadOnlyList<EbayCategorySuggestionDto>> SuggestCategoriesAsync(
        User actor,
        Guid id,
        string? marketplaceId,
        string? query,
        CancellationToken cancellationToken)
    {
        var account = await LoadVisibleAsync(actor, id, cancellationToken);
        var market = string.IsNullOrWhiteSpace(marketplaceId) ? "EBAY_US" : marketplaceId.Trim().ToUpperInvariant();
        var text = (query ?? string.Empty).Trim();
        if (text.Length < 3)
        {
            throw new AppException(400, "Nhập ít nhất 3 ký tự để gợi ý danh mục.", "validation_error",
                new Dictionary<string, string[]> { ["q"] = ["Tối thiểu 3 ký tự."] });
        }

        try
        {
            var token = await GetValidAccessTokenAsync(account, cancellationToken);
            var suggestions = await _sell.SuggestCategoriesAsync(token, market, text.Length > 200 ? text[..200] : text, cancellationToken);
            return suggestions.Select(EbayCategorySuggestionDto.From).ToList();
        }
        catch (EbaySellException ex)
        {
            throw new AppException(502, "Không lấy được gợi ý danh mục từ eBay. Thử lại sau hoặc kết nối lại cửa hàng.", "ebay_category_suggest_failed",
                new Dictionary<string, string[]> { ["ebayAccountId"] = [ex.Message] });
        }
    }

    public async Task<ConnectEbayAccountResponse> StartConnectAsync(
        User actor,
        Guid teamId,
        Guid? existingAccountId,
        bool allowOtherBrowser,
        CancellationToken cancellationToken)
    {
        EnsureCanManageTeam(actor, teamId);
        EnsureEbayConfigured();

        if (existingAccountId is Guid accountId)
        {
            var existing = await LoadVisibleAsync(actor, accountId, cancellationToken);
            if (existing.TeamId != teamId)
            {
                throw new AppException(400, "Store không thuộc team đã chọn.", "validation_error");
            }
        }

        var team = await _db.Teams.FirstOrDefaultAsync(t => t.Id == teamId && t.IsActive, cancellationToken);
        if (team is null)
        {
            throw new AppException(404, "Team không tồn tại hoặc đã bị vô hiệu hóa.", "not_found");
        }

        var state = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var http = _httpContextAccessor.HttpContext;
        string? nonceHash = null;
        if (allowOtherBrowser)
        {
            // Người vận hành giữ nhiều tài khoản eBay ở nhiều hồ sơ Chrome nên phải mở liên kết ở hồ sơ khác.
            // Bỏ ràng buộc trình duyệt: state vẫn là bí mật 32 byte, dùng một lần và hết hạn theo OAuthStateTtl,
            // nhưng ai cầm được liên kết trong hạn đều hoàn tất được. Ghi nhật ký để còn truy được về sau.
            _db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actor.Id,
                Action = "ebay.connect-link.cross-browser",
                EntityType = nameof(Team),
                EntityId = teamId.ToString(),
                CreatedAt = DateTimeOffset.UtcNow
            });
            await _db.SaveChangesAsync(cancellationToken);
            _logger.LogInformation(
                "Tạo liên kết OAuth eBay cho phép mở ở hồ sơ khác. Actor={ActorId} Team={TeamId} HanPhut={Minutes}",
                actor.Id, teamId, OAuthStateTtl.TotalMinutes);
        }
        else
        {
            // Mặc định: gắn state với trình duyệt đã bấm Kết nối bằng cookie HttpOnly, chỉ hash được lưu server.
            // Ai nhận được link authorize từ người khác sẽ không gắn được store của mình vào team người đó.
            var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            http?.Response.Cookies.Append(OAuthNonceCookie, nonce, new CookieOptions
            {
                HttpOnly = true,
                Secure = http.Request.IsHttps,
                SameSite = SameSiteMode.Lax,
                Path = "/api/integrations/ebay",
                MaxAge = OAuthStateTtl,
                IsEssential = true
            });
            nonceHash = http is null ? null : HashNonce(nonce);
        }
        await _states.SaveAsync(state, new OAuthStatePayload
        {
            UserId = actor.Id,
            TeamId = teamId,
            EbayAccountId = existingAccountId,
            Environment = _options.ResolvedEnvironment,
            CreatedAt = DateTimeOffset.UtcNow,
            BrowserNonceHash = nonceHash
        }, OAuthStateTtl, cancellationToken);

        var url =
            $"{_options.AuthorizeUrl}" +
            $"?client_id={Uri.EscapeDataString(_options.ClientId)}" +
            $"&redirect_uri={Uri.EscapeDataString(_options.RuName)}" +
            "&response_type=code" +
            "&prompt=login" +
            $"&scope={Uri.EscapeDataString(_options.Scopes)}" +
            $"&state={Uri.EscapeDataString(state)}";

        return new ConnectEbayAccountResponse
        {
            AuthorizationUrl = url,
            Environment = _options.ResolvedEnvironment,
            AllowOtherBrowser = allowOtherBrowser,
            ExpiresInMinutes = (int)OAuthStateTtl.TotalMinutes
        };
    }

    public async Task<(bool Ok, string FrontendUrl)> CompleteCallbackAsync(
        string? code,
        string? state,
        string? error,
        CancellationToken cancellationToken)
    {
        var frontend = _configuration["FRONTEND_ORIGIN"] ?? "http://localhost:5173";
        if (!string.IsNullOrWhiteSpace(error))
        {
            _logger.LogWarning("eBay OAuth thất bại: người dùng từ chối hoặc eBay trả lỗi. ErrorParam={Error}", error);
            return (false, $"{frontend}/ebay-accounts?error={Uri.EscapeDataString("Bạn đã từ chối quyền truy cập eBay.")}");
        }

        if (string.IsNullOrWhiteSpace(state))
        {
            _logger.LogWarning("eBay OAuth thất bại: callback không có state.");
            return (false, $"{frontend}/ebay-accounts?error={Uri.EscapeDataString("Thiếu OAuth state.")}");
        }

        var payload = await _states.ConsumeAsync(state, cancellationToken);
        if (payload is null)
        {
            _logger.LogWarning("eBay OAuth thất bại: state không còn trong kho (đã dùng, hoặc quá {Minutes} phút kể từ lúc bấm Kết nối eBay).", OAuthStateTtl.TotalMinutes);
            return (false, $"{frontend}/ebay-accounts?error={Uri.EscapeDataString($"Liên kết xác thực đã hết hạn hoặc đã dùng rồi (hạn {OAuthStateTtl.TotalMinutes:0} phút). Hãy bấm Kết nối eBay để tạo liên kết mới.")}");
        }

        if (payload.BrowserNonceHash is not null)
        {
            var http = _httpContextAccessor.HttpContext;
            var cookie = http?.Request.Cookies[OAuthNonceCookie];
            http?.Response.Cookies.Delete(OAuthNonceCookie, new CookieOptions { Path = "/api/integrations/ebay" });
            if (string.IsNullOrWhiteSpace(cookie) || !string.Equals(HashNonce(cookie), payload.BrowserNonceHash, StringComparison.Ordinal))
            {
                _logger.LogWarning("eBay OAuth thất bại: cookie nonce không khớp — callback đến từ trình duyệt/hồ sơ khác với nơi đã bấm Kết nối eBay. HasCookie={HasCookie}", !string.IsNullOrWhiteSpace(cookie));
                return (false, $"{frontend}/ebay-accounts?error={Uri.EscapeDataString("Liên kết được mở ở trình duyệt hoặc hồ sơ Chrome khác với nơi đã bấm Kết nối eBay. Hãy bấm Kết nối eBay rồi mở liên kết ngay trong chính cửa sổ đó.")}");
            }
        }

        if (string.IsNullOrWhiteSpace(code))
        {
            _logger.LogWarning("eBay OAuth thất bại: không có authorization code trong callback.");
            return (false, $"{frontend}/ebay-accounts?error={Uri.EscapeDataString("eBay không trả về authorization code.")}");
        }

        try
        {
            var tokens = await _ebay.ExchangeAuthorizationCodeAsync(code, cancellationToken);
            var identity = await _ebay.GetSellerIdentityAsync(tokens.AccessToken, cancellationToken);
            var account = await SaveConnectedAccountAsync(payload, tokens, identity, cancellationToken);
            // Kéo ngay đơn hàng + tài chính + tin nhắn 90 ngày cho cửa hàng vừa kết nối, không chờ cron 5 phút / 1 giờ.
            _logger.LogInformation("eBay OAuth thành công: cửa hàng {AccountId} đã kết nối, đã xếp job kéo dữ liệu nền.", account.Id);
            _jobs.Enqueue<AccountSyncNowJob>(job => job.Execute(account.Id));
            var name = Uri.EscapeDataString(account.StoreName ?? account.Username ?? account.EbayUserId);
            return (true, $"{frontend}/ebay-accounts?connected=1&store={name}");
        }
        catch (AppException ex)
        {
            _logger.LogWarning(ex, "eBay OAuth thất bại ở bước đổi token hoặc lưu cửa hàng.");
            return (false, $"{frontend}/ebay-accounts?error={Uri.EscapeDataString(ex.Message)}");
        }
        catch (EbayAuthRevokedException)
        {
            _logger.LogWarning("eBay OAuth thất bại: eBay báo token đã bị thu hồi.");
            return (false, $"{frontend}/ebay-accounts?error={Uri.EscapeDataString("Token eBay không còn hiệu lực. Hãy kết nối lại.")}");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "eBay OAuth thất bại ở bước đổi authorization code lấy token.");
            return (false, $"{frontend}/ebay-accounts?error={Uri.EscapeDataString("Không hoàn tất kết nối eBay. Kiểm tra Client ID, Secret, RuName và thử lại.")}");
        }
    }

    /// <summary>"Đồng bộ ngay" một cửa hàng: đơn hàng + tài chính chạy inline, trả số thật. Kế toán không được kích sync.</summary>
    public async Task<AccountSyncNowResult> SyncNowAsync(User actor, Guid id, AccountSyncNowService syncNow, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var account = await LoadVisibleAsync(actor, id, cancellationToken);
        if (account.Status != EbayAccountStatus.Active)
        {
            throw new AppException(409, "Cửa hàng chưa hoạt động — hãy kết nối lại eBay trước khi đồng bộ.", "ebay_reconnect_required");
        }

        _db.AuditLogs.Add(Audit(actor.Id, "ebay.sync-now", account.Id));
        await _db.SaveChangesAsync(cancellationToken);
        return await syncNow.RunAsync(account, includeInbox: false, cancellationToken);
    }

    public async Task DisconnectAsync(User actor, Guid id, CancellationToken cancellationToken)
    {
        var account = await LoadVisibleAsync(actor, id, cancellationToken, requireManage: true);
        account.Status = EbayAccountStatus.Disconnected;
        account.EncryptedAccessToken = string.Empty;
        account.EncryptedRefreshToken = string.Empty;
        account.DisconnectedAt = DateTimeOffset.UtcNow;
        account.DisconnectedByUserId = actor.Id;
        account.LastError = null;
        _db.AuditLogs.Add(Audit(actor.Id, "ebay.disconnect", id));
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<EbayAccountDto> RefreshAsync(User actor, Guid id, CancellationToken cancellationToken)
    {
        var account = await LoadVisibleAsync(actor, id, cancellationToken, requireManage: true);
        await RefreshTokensAsync(account, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        return EbayAccountDto.From(account);
    }

    public const string EbayTemporarilyUnavailable = "ebay_temporarily_unavailable";

    public async Task<string> GetValidAccessTokenAsync(EbayAccount account, CancellationToken cancellationToken)
    {
        if (account.Status is EbayAccountStatus.Disconnected or EbayAccountStatus.NeedsReconnect)
        {
            throw new AppException(409, "Store eBay cần kết nối lại.", "ebay_reconnect_required");
        }

        if (account.AccessTokenExpiresAt > DateTimeOffset.UtcNow.AddMinutes(2)
            && !string.IsNullOrWhiteSpace(account.EncryptedAccessToken))
        {
            return UnprotectTokenOrThrowReconnect(account, account.EncryptedAccessToken);
        }

        await RefreshTokensAsync(account, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        return UnprotectTokenOrThrowReconnect(account, account.EncryptedAccessToken);
    }

    private string UnprotectTokenOrThrowReconnect(EbayAccount account, string? protectedText)
    {
        if (string.IsNullOrWhiteSpace(protectedText))
        {
            throw new AppException(409, "Store eBay cần kết nối lại.", "ebay_reconnect_required");
        }

        try
        {
            return _protector.Unprotect(protectedText);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            _logger.LogWarning("Could not decrypt eBay token for account {AccountId} ({ErrorType}); reconnect required.", account.Id, ex.GetType().Name);
            throw new AppException(409, "Store eBay cần kết nối lại.", "ebay_reconnect_required");
        }
    }

    public async Task<EbayAccountDto> AssignUsersAsync(
        User actor,
        Guid id,
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken)
    {
        var uniqueIds = userIds.Distinct().ToList();
        if (uniqueIds.Count > 1)
        {
            throw new AppException(400, "Mỗi cửa hàng chỉ được giao cho một người phụ trách.", "validation_error",
                new Dictionary<string, string[]> { ["userIds"] = ["Chọn tối đa một người phụ trách."] });
        }
        await using var transaction = _db.Database.IsRelational()
            ? await _db.Database.BeginTransactionAsync(cancellationToken) : null;
        if (transaction is not null)
        {
            // Serialize simultaneous replacements of the same store's assignment.
            await _db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"EbayAccounts\" WHERE \"Id\" = {id} FOR UPDATE", cancellationToken);
        }
        var account = await LoadVisibleAsync(actor, id, cancellationToken, requireManage: true);
        var users = await _db.Users
            .Where(u => uniqueIds.Contains(u.Id) && u.IsActive)
            .ToListAsync(cancellationToken);

        if (users.Count != uniqueIds.Count)
        {
            throw new AppException(400, "Một hoặc nhiều user không tồn tại.", "validation_error",
                new Dictionary<string, string[]> { ["userIds"] = ["User không hợp lệ."] });
        }

        foreach (var user in users)
        {
            if (user.TeamId != account.TeamId)
            {
                throw new AppException(400, "Chỉ gán được nhân viên thuộc cùng team với store.", "validation_error",
                    new Dictionary<string, string[]> { ["userIds"] = ["User không thuộc team của store."] });
            }

            if (user.Role == UserRole.SystemAdmin)
            {
                throw new AppException(400, "Không cần gán System Admin vào store.", "validation_error");
            }
        }

        // Chỉ thêm/xoá phần chênh lệch. Thêm qua DbSet (không qua navigation) vì entity mới có Guid đặt sẵn
        // sẽ bị EF coi là "Modified" → UPDATE 0 dòng → DbUpdateConcurrencyException (lỗi 500 trước đây).
        var keep = users.Select(u => u.Id).ToHashSet();
        var stale = account.Assignments.Where(a => !keep.Contains(a.UserId)).ToList();
        _db.EbayAccountAssignments.RemoveRange(stale);
        foreach (var removed in stale)
        {
            account.Assignments.Remove(removed);
        }

        var already = account.Assignments.Select(a => a.UserId).ToHashSet();
        foreach (var user in users.Where(u => !already.Contains(u.Id)))
        {
            _db.EbayAccountAssignments.Add(new EbayAccountAssignment
            {
                Id = Guid.NewGuid(),
                EbayAccountId = account.Id,
                UserId = user.Id,
                AssignedAt = DateTimeOffset.UtcNow,
                AssignedByUserId = actor.Id
            });
        }

        _db.AuditLogs.Add(Audit(actor.Id, "ebay.assign", account.Id));
        await _db.SaveChangesAsync(cancellationToken);
        await _db.Entry(account).Collection(a => a.Assignments).Query().Include(a => a.User).LoadAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return EbayAccountDto.From(account);
    }

    public async Task MarkNeedsReconnectAsync(EbayAccount account, string message, CancellationToken cancellationToken)
    {
        MarkNeedsReconnect(account, message);
        await _db.SaveChangesAsync(cancellationToken);
    }

    private async Task RefreshTokensAsync(EbayAccount account, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(account.EncryptedRefreshToken))
        {
            MarkNeedsReconnect(account, "Thiếu refresh token. Hãy kết nối lại eBay.");
            await _db.SaveChangesAsync(cancellationToken);
            throw new AppException(409, "Store eBay cần kết nối lại.", "ebay_reconnect_required");
        }

        try
        {
            var refreshToken = UnprotectTokenOrThrowReconnect(account, account.EncryptedRefreshToken);
            var tokens = await _ebay.RefreshAsync(refreshToken, cancellationToken);
            ApplyTokens(account, tokens);
            account.Status = EbayAccountStatus.Active;
            account.LastError = null;
            account.LastSyncedAt = DateTimeOffset.UtcNow;
        }
        catch (EbayAuthRevokedException)
        {
            MarkNeedsReconnect(account, "Refresh token đã bị thu hồi. Hãy reconnect store.");
            await _db.SaveChangesAsync(cancellationToken);
            throw new AppException(409, "Store eBay cần kết nối lại vì token đã bị thu hồi.", "ebay_reconnect_required");
        }
        catch (EbayAuthTransientException ex)
        {
            // Lỗi tạm thời phía eBay: không đổi trạng thái store, để job/người dùng thử lại.
            throw new AppException(503, "eBay tạm thời không cấp token. Thử lại sau ít phút.", EbayTemporarilyUnavailable, new Dictionary<string, string[]> { ["ebayAccountId"] = [ex.Message] });
        }
    }

    private async Task<EbayAccount> SaveConnectedAccountAsync(
        OAuthStatePayload payload,
        EbayTokenSet tokens,
        EbaySellerIdentity identity,
        CancellationToken cancellationToken)
    {
        var existingForSeller = await _db.EbayAccounts
            .Include(a => a.Assignments)
            .FirstOrDefaultAsync(a =>
                a.TeamId == payload.TeamId
                && a.EbayUserId == identity.UserId
                && a.Environment == payload.Environment,
                cancellationToken);

        if (existingForSeller is not null
            && existingForSeller.Status != EbayAccountStatus.Disconnected
            && payload.EbayAccountId is Guid reconnectId
            && existingForSeller.Id != reconnectId)
        {
            throw new AppException(409, "Seller eBay này đã được kết nối với team.", "duplicate_ebay_account");
        }

        if (existingForSeller is not null
            && existingForSeller.Status != EbayAccountStatus.Disconnected
            && payload.EbayAccountId is null)
        {
            throw new AppException(409, "Seller eBay này đã được kết nối với team.", "duplicate_ebay_account");
        }

        EbayAccount account;
        if (payload.EbayAccountId is Guid accountId)
        {
            account = await _db.EbayAccounts
                .Include(a => a.Assignments)
                .FirstAsync(a => a.Id == accountId, cancellationToken);
            if (!string.IsNullOrWhiteSpace(account.EbayUserId)
                && !string.Equals(account.EbayUserId, identity.UserId, StringComparison.OrdinalIgnoreCase))
            {
                // Reconnect nhưng đăng nhập eBay bằng seller khác: không được gán token/ID của seller B vào
                // store A (listing, đơn, assignment của A sẽ bị trộn dữ liệu của B).
                throw new AppException(409,
                    "Bạn đang đăng nhập eBay bằng một seller khác với store cần kết nối lại. Đăng xuất eBay rồi đăng nhập đúng seller, hoặc kết nối thành store mới.",
                    "reconnect_seller_mismatch");
            }
        }
        else if (existingForSeller is not null)
        {
            account = existingForSeller;
        }
        else
        {
            account = new EbayAccount
            {
                Id = Guid.NewGuid(),
                TeamId = payload.TeamId,
                EbayUserId = identity.UserId,
                Environment = payload.Environment,
                ConnectedAt = DateTimeOffset.UtcNow
            };
            _db.EbayAccounts.Add(account);
        }

        account.EbayUserId = identity.UserId;
        account.Username = identity.Username;
        account.StoreName = identity.StoreName ?? identity.Username;
        account.Environment = payload.Environment;
        account.ConnectedByUserId = payload.UserId;
        account.DisconnectedAt = null;
        account.DisconnectedByUserId = null;
        ApplyTokens(account, tokens);
        account.Status = EbayAccountStatus.Active;
        account.LastError = null;
        account.LastSyncedAt = DateTimeOffset.UtcNow;
        _db.AuditLogs.Add(Audit(payload.UserId, payload.EbayAccountId is null ? "ebay.connect" : "ebay.reconnect", account.Id));
        await _db.SaveChangesAsync(cancellationToken);
        return account;
    }

    private void ApplyTokens(EbayAccount account, EbayTokenSet tokens)
    {
        account.EncryptedAccessToken = _protector.Protect(tokens.AccessToken);
        if (!string.IsNullOrWhiteSpace(tokens.RefreshToken))
        {
            account.EncryptedRefreshToken = _protector.Protect(tokens.RefreshToken);
        }

        account.AccessTokenExpiresAt = DateTimeOffset.UtcNow.AddSeconds(Math.Max(tokens.ExpiresIn - 30, 60));
        if (tokens.RefreshTokenExpiresIn is int refreshExpires)
        {
            account.RefreshTokenExpiresAt = DateTimeOffset.UtcNow.AddSeconds(refreshExpires);
        }
    }

    private static void MarkNeedsReconnect(EbayAccount account, string message)
    {
        account.Status = EbayAccountStatus.NeedsReconnect;
        account.LastError = message;
        account.EncryptedAccessToken = string.Empty;
    }

    internal IQueryable<EbayAccount> VisibleAccounts(User actor)
    {
        var query = _db.EbayAccounts.AsQueryable();
        if (actor.Role == UserRole.SystemAdmin)
        {
            return query;
        }

        if (actor.Role is UserRole.TeamAdmin or UserRole.Accountant)
        {
            return actor.TeamId is null ? query.Where(_ => false) : query.Where(a => a.TeamId == actor.TeamId);
        }

        return query.Where(a => a.TeamId == actor.TeamId && a.Assignments.Count == 1 && a.Assignments.Any(x => x.UserId == actor.Id));
    }

    private async Task<EbayAccount> LoadVisibleAsync(
        User actor,
        Guid id,
        CancellationToken cancellationToken,
        bool requireManage = false)
    {
        var account = await _db.EbayAccounts
            .Include(a => a.Team)
            .Include(a => a.Assignments).ThenInclude(a => a.User)
            .FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

        if (account is null || !AccessRules.CanAccessEbayAccount(actor, account))
        {
            throw new AppException(404, "Không tìm thấy eBay store.", "not_found");
        }

        if (requireManage)
        {
            EnsureCanManageTeam(actor, account.TeamId);
        }

        return account;
    }

    private static string HashNonce(string nonce) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(nonce)));

    private static void EnsureCanManageTeam(User actor, Guid teamId)
    {
        if (actor.Role is UserRole.Employee or UserRole.Accountant || !AccessRules.CanAccessTeam(actor, teamId))
        {
            throw new AppException(403, "Bạn không có quyền kết nối hoặc gán store cho team này.", "forbidden");
        }
    }

    private void EnsureEbayConfigured()
    {
        if (string.IsNullOrWhiteSpace(_options.ClientId)
            || string.IsNullOrWhiteSpace(_options.ClientSecret)
            || string.IsNullOrWhiteSpace(_options.RuName))
        {
            throw new AppException(
                400,
                "Chưa cấu hình eBay Sandbox. Mở file .env và điền EBAY_CLIENT_ID, EBAY_CLIENT_SECRET, EBAY_RU_NAME. Không gửi secret vào chat.",
                "ebay_not_configured");
        }
    }

    private static AuditLog Audit(Guid userId, string action, Guid accountId) => new()
    {
        Id = Guid.NewGuid(),
        ActorUserId = userId,
        Action = action,
        EntityType = nameof(EbayAccount),
        EntityId = accountId.ToString(),
        CreatedAt = DateTimeOffset.UtcNow
    };
}

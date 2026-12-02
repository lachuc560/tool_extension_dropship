using System.Text.Json;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.EbayAccounts;
using EbayManager.Api.Integrations.Ebay;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Ebay;

public class CategoryAspectsDto
{
    public string MarketplaceId { get; set; } = "EBAY_US";
    public string CategoryId { get; set; } = string.Empty;
    public string CategoryName { get; set; } = string.Empty;
    public string CategoryPath { get; set; } = string.Empty;
    public bool? Leaf { get; set; }
    public string? CategoryTreeVersion { get; set; }
    public DateTimeOffset? FetchedAt { get; set; }
    public bool FromCache { get; set; }
    public IReadOnlyList<CategoryAspect> Aspects { get; set; } = [];
    public List<string> Warnings { get; set; } = [];
}

public class CategorySuggestionsDto
{
    public string MarketplaceId { get; set; } = "EBAY_US";
    public IReadOnlyList<EbayCategorySuggestion> Suggestions { get; set; } = [];
    public List<string> Warnings { get; set; } = [];
}

public class EbayTaxonomyService(
    AppDbContext db,
    IEbayAuthClient auth,
    IEbaySellClient ebay,
    EbayAccountService accounts,
    ILogger<EbayTaxonomyService> logger)
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromDays(7);
    // Chặn các request đồng thời cùng danh mục cùng tải lại trong một tiến trình;
    // số khóa cố định để truy vấn danh mục bất kỳ không làm tăng bộ nhớ vô hạn.
    private static readonly SemaphoreSlim[] CacheGates = Enumerable.Range(0, 64).Select(_ => new SemaphoreSlim(1, 1)).ToArray();

    public async Task<CategoryAspectsDto> GetAspectsAsync(User actor, string? marketplaceId, string? categoryId,
        CancellationToken ct, bool refresh = false, bool allowShopFallback = true)
    {
        var market = NormalizeMarketplace(marketplaceId);
        var category = categoryId?.Trim() ?? string.Empty;
        if (category.Length == 0 || category.Length > 40 || !category.All(char.IsAsciiDigit))
            throw CategoryError("Chọn mã danh mục eBay hợp lệ.");
        if (refresh && actor.Role is not (UserRole.TeamAdmin or UserRole.SystemAdmin))
            throw new AppException(403, "Chỉ quản trị viên được làm mới cache danh mục.", "forbidden");

        var warnings = new List<string>();
        var gate = CacheGates[(int)((uint)HashCode.Combine(market, category) % (uint)CacheGates.Length)];
        await gate.WaitAsync(ct);
        try
        {
            var result = await WithTokenAsync(actor, async token =>
            {
                // Kiểm phiên bản nhẹ ở mỗi lượt đọc để thay đổi của eBay hết hiệu lực cache ngay;
                // chỉ get_item_aspects_for_category và metadata danh mục được giữ trong TTL 7 ngày.
                var version = await ebay.GetCategoryTreeVersionAsync(token, market, ct);
                var cached = await db.EbayCategoryAspectCache
                    .FirstOrDefaultAsync(x => x.MarketplaceId == market && x.CategoryId == category, ct);
                if (!refresh && cached is not null && cached.FetchedAt > DateTimeOffset.UtcNow - CacheTtl
                    && (version is null || version == cached.CategoryTreeVersion))
                {
                    try
                    {
                        var payload = JsonSerializer.Deserialize<CategoryAspectsDto>(cached.PayloadJson);
                        if (payload is { Leaf: true })
                        {
                            payload.FromCache = true;
                            payload.FetchedAt = cached.FetchedAt;
                            payload.CategoryTreeVersion = cached.CategoryTreeVersion;
                            payload.Warnings = [];
                            return payload;
                        }
                    }
                    catch (JsonException)
                    {
                        // Bản cache hỏng phải được tải lại thay vì trả dữ liệu thiếu cho form.
                    }
                }

                var info = await ebay.GetCategoryAsync(token, market, category, ct);
                if (info is null || !info.Leaf)
                    throw CategoryError("Chọn danh mục lá của eBay; danh mục này không tồn tại hoặc còn danh mục con.");

                logger.LogInformation("eBay taxonomy: tải aspects marketplace={MarketplaceId} category={CategoryId}", market, category);
                var aspects = await ebay.GetCategoryAspectsAsync(token, market, category, ct);
                var fresh = new CategoryAspectsDto
                {
                    MarketplaceId = market, CategoryId = category, CategoryName = info.Name, CategoryPath = info.Path,
                    Leaf = info.Leaf, CategoryTreeVersion = version, FetchedAt = DateTimeOffset.UtcNow, Aspects = aspects
                };
                cached ??= new EbayCategoryAspectCache { MarketplaceId = market, CategoryId = category };
                cached.CategoryTreeVersion = version;
                cached.FetchedAt = fresh.FetchedAt.Value;
                // Chỉ cache dữ liệu công khai: cảnh báo fallback phụ thuộc quyền actor và không được lưu chung.
                cached.PayloadJson = JsonSerializer.Serialize(fresh);
                if (db.Entry(cached).State == EntityState.Detached) db.EbayCategoryAspectCache.Add(cached);
                await db.SaveChangesAsync(ct);
                return fresh;
            }, warnings, ct, allowShopFallback);
            result.Warnings.AddRange(warnings);
            if (result.Aspects.Count == 0)
                result.Warnings.Add("Chưa lấy được aspect từ eBay cho danh mục này. Hãy thử lại sau.");
            return result;
        }
        catch (Exception ex) when (IsProviderFailure(ex))
        {
            ct.ThrowIfCancellationRequested();
            // Không đưa exception của provider vào response/log vì có thể chứa thông tin xác thực.
            warnings.Add("Chưa lấy được aspect từ eBay. Hãy thử lại sau.");
            return new CategoryAspectsDto { MarketplaceId = market, CategoryId = category, Warnings = warnings };
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<CategorySuggestionsDto> SuggestCategoriesAsync(User actor, string? marketplaceId, string? q, CancellationToken ct)
    {
        var result = new CategorySuggestionsDto { MarketplaceId = NormalizeMarketplace(marketplaceId) };
        var query = q?.Trim() ?? string.Empty;
        if (query.Length == 0) return result;
        if (query.Length > 200)
            throw new AppException(400, "Từ khóa danh mục quá dài.", "validation_error",
                new Dictionary<string, string[]> { ["q"] = ["Nhập tối đa 200 ký tự."] });
        try
        {
            result.Suggestions = await WithTokenAsync(actor,
                token => ebay.SuggestCategoriesAsync(token, result.MarketplaceId, query, ct), result.Warnings, ct);
        }
        catch (Exception ex) when (IsProviderFailure(ex))
        {
            ct.ThrowIfCancellationRequested();
            result.Warnings.Add("Chưa lấy được gợi ý danh mục từ eBay. Hãy thử lại sau.");
        }
        return result;
    }

    private async Task<T> WithTokenAsync<T>(User actor, Func<string, Task<T>> action, List<string> warnings, CancellationToken ct,
        bool allowShopFallback = true)
    {
        string token;
        try
        {
            token = await auth.GetApplicationTokenAsync(ct);
        }
        catch (InvalidOperationException)
        {
            // Thiếu cấu hình ứng dụng là lỗi provider, không phải lý do mượn token một shop bất kỳ.
            throw new AppException(502, "Không lấy được application token eBay.", "ebay_token_unavailable");
        }
        try
        {
            return await action(token);
        }
        // Luồng map/AI của E2 chỉ dùng application token; các endpoint E1 giữ chính sách fallback đã có.
        catch (EbaySellException ex) when (allowShopFallback && ex.HttpStatus is 401 or 403)
        {
            // Lọc quyền trước khi chọn shop mới nhất để không lấy nhầm shop chưa được gán cho nhân viên.
            var account = await accounts.VisibleAccounts(actor).Where(x => x.Status == EbayAccountStatus.Active)
                .OrderByDescending(x => x.ConnectedAt).FirstOrDefaultAsync(ct);
            if (account is null) throw;
            warnings.Add("eBay từ chối application token; đang dùng quyền của cửa hàng bạn được phép xem.");
            var shopToken = await accounts.GetValidAccessTokenAsync(account, ct);
            return await action(shopToken);
        }
    }

    private static bool IsProviderFailure(Exception ex) => ex is EbaySellException or EbayAuthTransientException
        or EbayAuthRevokedException or HttpRequestException or JsonException
        || ex is AppException { ErrorCode: not "validation_error" };

    private static string NormalizeMarketplace(string? marketplaceId)
    {
        var market = string.IsNullOrWhiteSpace(marketplaceId) ? "EBAY_US" : marketplaceId.Trim().ToUpperInvariant();
        if (market.Length > 20 || !market.StartsWith("EBAY_", StringComparison.Ordinal)
            || !market.All(c => char.IsAsciiLetterUpper(c) || c == '_'))
            throw new AppException(400, "Marketplace eBay không hợp lệ.", "validation_error",
                new Dictionary<string, string[]> { ["marketplaceId"] = ["Chọn marketplace eBay hợp lệ."] });
        return market;
    }

    private static AppException CategoryError(string message) => new(400, message, "validation_error",
        new Dictionary<string, string[]> { ["categoryId"] = [message] });
}

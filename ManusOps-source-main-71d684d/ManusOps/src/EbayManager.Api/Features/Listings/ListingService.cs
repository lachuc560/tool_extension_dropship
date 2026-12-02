using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Common.Catalog;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Common.Text;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Ebay;
using EbayManager.Api.Features.EbayAccounts;
using EbayManager.Api.Features.Products;
using EbayManager.Api.Hubs;
using EbayManager.Api.Integrations.Ebay;
using EbayManager.Api.Integrations.Ai;
using System.Text.Json;
using Hangfire;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Listings;

public class ListingService
{
    private readonly AppDbContext _db;
    private readonly ListingVariantService _variants;
    private readonly IEbaySellClient _ebay;
    private readonly EbayAccountService _accounts;
    private readonly EbayTaxonomyService _taxonomy;
    private readonly IBackgroundJobClient _jobs;
    private readonly IRealtimeNotifier _realtime;
    private readonly EbayAuthOptions _authOptions;
    private readonly ILogger<ListingService> _logger;

    public ListingService(
        AppDbContext db,
        IEbaySellClient ebay,
        EbayAccountService accounts,
        EbayTaxonomyService taxonomy,
        IBackgroundJobClient jobs,
        IRealtimeNotifier realtime,
        Microsoft.Extensions.Options.IOptions<EbayAuthOptions> authOptions,
        ILogger<ListingService> logger,
        IAiTextClient ai)
    {
        _db = db;
        _variants = new ListingVariantService(db, ai);
        _ebay = ebay;
        _accounts = accounts;
        _taxonomy = taxonomy;
        _jobs = jobs;
        _realtime = realtime;
        _authOptions = authOptions.Value;
        _logger = logger;
    }

    public async Task<IReadOnlyList<ListingDto>> ListAsync(User actor, string? status, string? channel, CancellationToken cancellationToken)
    {
        IQueryable<Listing> query = Visible(actor)
            .Include(l => l.Product)
            .ThenInclude(p => p.Images)
            .Include(l => l.EbayAccount);
        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<ListingStatus>(status, true, out var parsed))
        {
            query = query.Where(l => l.Status == parsed);
        }

        if (!string.IsNullOrWhiteSpace(channel))
        {
            var parsedChannel = CatalogRules.ParseChannel(channel);
            query = query.Where(l => l.Channel == parsedChannel);
        }

        var rows = await query.AsNoTracking().OrderByDescending(l => l.UpdatedAt).Take(200).ToListAsync(cancellationToken);
        return rows.Select(l => ListingDto.From(l)).ToList();
    }

    public async Task<ListingDto> GetAsync(User actor, Guid id, CancellationToken cancellationToken)
    {
        var listing = await Visible(actor)
            .Include(l => l.Product)
            .ThenInclude(p => p.Images)
            .Include(l => l.EbayAccount)
            .Include(l => l.Logs)
            .AsNoTracking()
            .FirstOrDefaultAsync(l => l.Id == id, cancellationToken);
        if (listing is null)
        {
            throw new AppException(404, "Không tìm thấy listing.", "not_found");
        }

        return ListingDto.From(listing, includeLogs: true);
    }

    public Task<ListingDto> CreateAsync(User actor, CreateListingRequest request, CancellationToken cancellationToken) =>
        CreateCoreAsync(actor, request, null, cancellationToken);

    private async Task<ListingDto> CreateCoreAsync(User actor, CreateListingRequest request,
        BulkListingTarget? pricing, CancellationToken cancellationToken, int variantSeed = 0)
    {
        AccessRules.EnsureCanOperate(actor);
        ValidateVariantMode(request.VariantMode);
        var product = await LoadProductAsync(actor, request.ProductId, cancellationToken);
        var account = await LoadAccountAsync(actor, request.EbayAccountId, cancellationToken);
        var sku = NormalizeSku(product, request.Sku);
        var existing = await ExistingSkusAsync([account.Id], [sku], cancellationToken);
        var marketplaceId = NormalizeMarketplace(request.MarketplaceId);
        var priceMode = pricing?.PriceMode?.Trim() ?? "Product";
        // Giá tính từ nguồn VND không phải giá USD người dùng duyệt; chỉ Set được coi là giá nhập rõ ràng.
        var explicitPrice = pricing is null ? request.Price.HasValue : priceMode == "Set" && pricing.PriceValue.HasValue;
        var rejection = PairRejection(product, account, sku, existing, marketplaceId, explicitPrice);
        if (rejection is not null) throw rejection.Value.Error;
        var price = pricing is null ? request.Price ?? product.SalePrice : ResolveBulkPrice(product, priceMode, pricing.PriceValue);

        var listing = new Listing
        {
            Id = Guid.NewGuid(),
            TeamId = product.TeamId,
            ProductId = product.Id,
            Channel = product.Channel,
            ListingTemplateId = product.ListingTemplateId,
            EbayAccountId = account.Id,
            CreatedByUserId = actor.Id,
            MarketplaceId = marketplaceId,
            CategoryId = await ResolveCategoryAsync(product, request.CategoryId, cancellationToken),
            Sku = sku,
            Quantity = request.Quantity ?? product.Quantity,
            Price = price,
            Currency = MarketplaceCurrency(marketplaceId),
            ItemLocation = request.ItemLocation?.Trim() ?? string.Empty,
            MerchantLocationKey = string.IsNullOrWhiteSpace(request.MerchantLocationKey) ? "default" : request.MerchantLocationKey.Trim(),
            FulfillmentPolicyId = request.FulfillmentPolicyId?.Trim() ?? string.Empty,
            PaymentPolicyId = request.PaymentPolicyId?.Trim() ?? string.Empty,
            ReturnPolicyId = request.ReturnPolicyId?.Trim() ?? string.Empty,
            Status = ListingStatus.Draft,
            CorrelationId = Guid.NewGuid().ToString("N"),
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };
        _db.Listings.Add(listing);
        _db.AuditLogs.Add(Audit(actor.Id, "listing.create", listing.Id));
        await _db.SaveChangesAsync(cancellationToken);
        listing.Product = product;
        listing.EbayAccount = account;
        string? variantWarning = null;
        if (request.VariantMode == "ai")
        {
            AiVariantSuggestion? suggestion = null;
            try
            {
                suggestion = await _variants.GenerateAsync(listing, variantSeed, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Nháp đã lưu; chỉ lỗi đề xuất được hạ thành cảnh báo, lỗi lưu DB vẫn phải báo thất bại.
                _logger.LogWarning("Không sinh được biến thể cho listing {ListingId}: {ErrorType}", listing.Id, ex.GetType().Name);
                variantWarning = "Chưa sinh được biến thể, dùng nội dung sản phẩm.";
            }
            if (suggestion is not null)
            {
                await _variants.ApplyAsync(listing, suggestion, suggestion.Source);
                await _db.SaveChangesAsync(cancellationToken);
                variantWarning = suggestion.Warnings.Count == 0 ? null : string.Join(" ", suggestion.Warnings);
            }
        }
        var dto = ListingDto.From(listing);
        dto.VariantWarning = variantWarning;
        return dto;
    }

    private static void ValidateVariantMode(string? mode)
    {
        if (mode is not ("none" or "ai"))
            throw new AppException(400, "Chế độ biến thể không hợp lệ.", "validation_error", new Dictionary<string, string[]> { ["variantMode"] = ["Chọn none hoặc ai."] });
    }

    private static void EnsureContentEditable(Listing listing)
    {
        if (listing.Status is not (ListingStatus.Draft or ListingStatus.Failed))
            throw new AppException(409, "Listing đã đăng, sửa nội dung trên eBay bằng Revise (đợt sau)", "listing_not_editable");
    }

    public async Task<AiVariantSuggestion> SuggestVariantAsync(User actor, Guid id, int? seed, CancellationToken ct)
    {
        AccessRules.EnsureCanOperate(actor);
        var listing = await LoadVisibleAsync(actor, id, ct);
        EnsureContentEditable(listing);
        return await _variants.GenerateAsync(listing, seed, ct);
    }

    public async Task<ListingDto> UpdateContentAsync(User actor, Guid id, UpdateListingContentRequest request, CancellationToken ct)
    {
        AccessRules.EnsureCanOperate(actor);
        var listing = await LoadVisibleAsync(actor, id, ct);
        EnsureContentEditable(listing);
        if (request.Title is null && request.Description is null && request.ImageOrder is null) return ListingDto.From(listing);
        var errors = new Dictionary<string, string[]>();
        var title = request.Title?.Trim();
        if (title is { Length: > 0 } && (title.Length is < 3 or > 80)) errors["title"] = ["Tiêu đề phải từ 3 đến 80 ký tự."];
        if (request.Description is { Length: > 50000 }) errors["description"] = ["Mô tả tối đa 50.000 ký tự."];
        var guard = ListingContent.TextGuard(listing.Product);
        if (guard.Violations(request.Title).Count > 0) errors["title"] = ["Tiêu đề không được chứa thông tin liên hệ ngoài eBay."];
        var violations = guard.Violations(request.Description);
        if (violations.Count > 0) errors["description"] = violations.ToArray();
        if (request.ImageOrder is { Count: > 0 } order && (order.Count > 24 || order.Distinct().Count() != order.Count || order.Any(id => !listing.Product.Images.Any(i => i.Id == id))))
            errors["imageOrder"] = ["Chọn từ 1 đến 24 ảnh của sản phẩm, không lặp ảnh."];
        if (errors.Count > 0) throw new AppException(400, "Nội dung riêng chưa hợp lệ.", "validation_error", errors);
        if (request.Title is not null) listing.Title = string.IsNullOrEmpty(title) ? null : title;
        if (request.Description is not null) listing.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description;
        if (request.ImageOrder is not null) listing.ImageOrderJson = request.ImageOrder.Count == 0 ? null : JsonSerializer.Serialize(request.ImageOrder);
        listing.VariantSource = listing.Title is null && listing.Description is null && listing.ImageOrderJson is null ? null : "user";
        listing.VariantGeneratedAt = null;
        listing.UpdatedAt = DateTimeOffset.UtcNow;
        _db.AuditLogs.Add(Audit(actor.Id, "listing.content_update", listing.Id));
        await _db.SaveChangesAsync(ct);
        return ListingDto.From(listing);
    }

    public async Task<IReadOnlyList<ListingPrecheckItem>> PrecheckAsync(
        User actor, ListingPrecheckRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var productIds = request.ProductIds.Distinct().ToArray();
        var accountIds = request.EbayAccountIds.Distinct().ToArray();
        ValidatePairCount(productIds.Length, accountIds.Length);

        // Lọc quyền ngay trong truy vấn để shop ẩn và sản phẩm khác team không xuất hiện trong kết quả.
        var products = await VisibleProducts(actor).AsNoTracking()
            .Include(p => p.Aspects).Include(p => p.ListingTemplate)
            .Where(p => productIds.Contains(p.Id)).ToListAsync(cancellationToken);
        var accounts = await _accounts.VisibleAccounts(actor).AsNoTracking()
            .Where(a => accountIds.Contains(a.Id)).ToListAsync(cancellationToken);
        var existing = await ExistingSkusAsync(accounts.Select(a => a.Id).ToArray(),
            products.Select(p => NormalizeSku(p)).Distinct().ToArray(), cancellationToken);
        var targets = request.Targets.GroupBy(t => t.EbayAccountId).ToDictionary(g => g.Key, g => g.First());
        // Cache E1 vẫn kiểm phiên bản khi đọc: gộp ngay trong lượt này để cả bước kiểm phiên bản
        // lẫn tải aspect chỉ chạy một lần cho mỗi marketplace + danh mục, không phải mỗi cặp.
        var aspectsByCategory = new Dictionary<(string MarketplaceId, string CategoryId), CategoryAspectsDto>();
        var items = new List<ListingPrecheckItem>();
        foreach (var product in products)
        {
            foreach (var account in accounts)
            {
                targets.TryGetValue(account.Id, out var target);
                var marketplaceId = NormalizeMarketplace(string.IsNullOrWhiteSpace(target?.MarketplaceId)
                    ? request.MarketplaceId : target.MarketplaceId);
                var sku = NormalizeSku(product);
                var rejection = PairRejection(product, account, sku, existing, marketplaceId, false);
                var item = new ListingPrecheckItem { ProductId = product.Id, EbayAccountId = account.Id };
                // Cặp đã bị chặn hoặc trùng SKU không cần hỏi taxonomy và vẫn giữ lý do ưu tiên cũ.
                if (rejection is null)
                {
                    var categoryId = await ResolveCategoryAsync(product,
                        string.IsNullOrWhiteSpace(target?.CategoryId) ? request.CategoryId : target.CategoryId, cancellationToken);
                    if (!string.IsNullOrWhiteSpace(categoryId))
                    {
                        var key = (marketplaceId, categoryId);
                        if (!aspectsByCategory.TryGetValue(key, out var taxonomy))
                        {
                            try
                            {
                                taxonomy = await _taxonomy.GetAspectsAsync(actor, marketplaceId, categoryId, cancellationToken);
                            }
                            catch (AppException ex) when (ex.ErrorCode == "validation_error" && ex.FieldErrors?.ContainsKey("categoryId") == true)
                            {
                                // Danh mục cũ không còn dùng được chỉ cảnh báo nhóm đó, không làm mất các cặp hợp lệ.
                                taxonomy = new CategoryAspectsDto { Leaf = false, Warnings = [ex.Message] };
                            }
                            aspectsByCategory.Add(key, taxonomy);
                        }
                        // Không có dữ liệu từ provider chưa chứng minh là đủ thuộc tính; giữ cảnh báo để UI tránh báo xanh.
                        item.Warnings = taxonomy.Warnings.ToArray();
                        item.MissingAspects = MissingRequiredAspects(product, taxonomy.Aspects).Take(5).ToArray();
                        if (taxonomy.Leaf == false) categoryId = string.Empty;
                    }
                    rejection = PairRejection(product, account, sku, existing, marketplaceId, false,
                        categoryId, item.MissingAspects);
                }
                item.Outcome = rejection?.Outcome ?? "Ok";
                items.Add(item);
            }
        }
        return items;
    }

    private static string NormalizeSku(Product product, string? sku = null) => (sku ?? product.Sku).Trim().ToUpperInvariant();

    private async Task<HashSet<(Guid AccountId, string Sku)>> ExistingSkusAsync(
        Guid[] accountIds, string[] skus, CancellationToken cancellationToken)
    {
        // Tải một lần cho cả bảng; điều kiện SKU/chưa Ended dùng chung với lúc tạo để tránh lệch kết quả.
        var rows = await _db.Listings.AsNoTracking()
            .Where(l => accountIds.Contains(l.EbayAccountId) && skus.Contains(l.Sku) && l.Status != ListingStatus.Ended)
            .Select(l => new { l.EbayAccountId, l.Sku }).ToListAsync(cancellationToken);
        return rows.Select(l => (l.EbayAccountId, l.Sku)).ToHashSet();
    }

    private static (string Outcome, AppException Error)? PairRejection(
        Product product, EbayAccount account, string sku, HashSet<(Guid AccountId, string Sku)> existing,
        string marketplaceId, bool explicitPrice, string? categoryId = null, string[]? missingAspects = null)
    {
        // Giữ ngoại lệ sản phẩm nhập tay; sản phẩm nguồn phải xử lý ảnh và duyệt nội dung như CreateAsync trước đây.
        if (product.SourceProductId is not null && !ProductEnrichmentState.CanCreateListing(product))
            return ("ProductNotReady", new AppException(409, "Sản phẩm chưa sẵn sàng listing. Hoàn tất xử lý ảnh và duyệt nội dung AI trước.", "product_not_ready"));
        if (product.TeamId != account.TeamId)
            return ("TeamMismatch", new AppException(400, "Product và eBay store phải cùng team.", "validation_error"));
        if (account.Status != EbayAccountStatus.Active)
            return ("StoreNotActive", new AppException(409, "Cửa hàng chưa hoạt động. Kết nối lại cửa hàng trước khi tạo listing.", "store_not_active"));
        if (existing.Contains((account.Id, sku)))
            return ("Duplicate", new AppException(409, "SKU này đã có listing trên store. Mở listing hiện có.", "duplicate_listing"));
        if (!explicitPrice && !string.Equals(product.Currency.Trim(), MarketplaceCurrency(marketplaceId), StringComparison.OrdinalIgnoreCase))
            return ("CurrencyMismatch", PriceError($"Giá vốn đang là {product.Currency.Trim().ToUpperInvariant()}; đặt giá bán {MarketplaceCurrency(marketplaceId)} cho cửa hàng này"));
        // Chỉ precheck truyền danh mục: thiếu thuộc tính/danh mục vẫn được tạo Draft để bổ sung sau.
        if (categoryId is not null && string.IsNullOrWhiteSpace(categoryId))
            return ("NoCategory", new AppException(400, "Chưa chọn danh mục eBay. Mở sản phẩm → khối Item specifics.", "no_category"));
        if (missingAspects is { Length: > 0 })
            return ("MissingAspects", new AppException(400, $"Thiếu required aspects: {string.Join(", ", missingAspects)}. Mở sản phẩm → khối Item specifics.", "missing_aspects"));
        return null;
    }

    private static readonly HashSet<string> InternalSourceAspectNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "ASIN", "Date First Available", "Best Sellers Rank", "Customer Reviews"
    };

    private static IEnumerable<string> MissingRequiredAspects(
        Product product,
        IReadOnlyList<CategoryAspect> aspects,
        IReadOnlyList<ProductVariant>? variants = null)
    {
        // Ô chỉ có tên nhưng giá trị rỗng chưa đủ để đăng; duyệt danh sách eBay để giữ đúng thứ tự ô cần điền.
        var have = product.Aspects.Where(a => !string.IsNullOrWhiteSpace(a.Value))
            .Select(a => a.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (variants is { Count: >= 2 })
        {
            var active = variants.Where(v => v.Quantity > 0).ToList();
            if (active.Count >= 2)
            {
                if (active.All(v => !string.IsNullOrWhiteSpace(v.Color))) have.Add("Color");
                if (active.All(v => !string.IsNullOrWhiteSpace(v.Size))) have.Add("Size");
            }
        }
        return aspects.Where(a => a.Required && !have.Contains(a.Name)).Select(a => a.Name);
    }

    private static string NormalizeMarketplace(string? marketplaceId) =>
        string.IsNullOrWhiteSpace(marketplaceId) ? "EBAY_US" : marketplaceId.Trim().ToUpperInvariant();

    private static string MarketplaceCurrency(string marketplaceId) => NormalizeMarketplace(marketplaceId) switch
    {
        "EBAY_GB" => "GBP",
        "EBAY_CA" => "CAD",
        "EBAY_AU" => "AUD",
        "EBAY_DE" => "EUR",
        _ => "USD"
    };

    private static AppException PriceError(string message) =>
        new(400, message, "validation_error", new Dictionary<string, string[]> { ["price"] = [message] });

    private static decimal ResolveBulkPrice(Product product, string mode, decimal? value)
    {
        if (mode is not ("Product" or "Set" or "Percent" or "Delta"))
            throw PriceError("Chế độ giá không hợp lệ.");
        if (mode != "Product" && value is null)
            throw PriceError("Nhập giá trị cho chế độ giá đã chọn.");
        try
        {
            var price = mode switch
            {
                "Set" => value!.Value,
                "Percent" => product.SalePrice * (1 + value!.Value / 100m),
                "Delta" => product.SalePrice + value!.Value,
                _ => product.SalePrice
            };
            // Làm tròn trước khi kiểm tra để 0,004 không trở thành bản nháp giá 0; 12,995 được làm tròn thành 13,00.
            price = decimal.Round(price, 2, MidpointRounding.AwayFromZero);
            if (price <= 0) throw PriceError("Giá sau điều chỉnh phải lớn hơn 0");
            // Cột Price là numeric(18,2); chặn trước SaveChanges để giá quá lớn không làm hỏng cả đợt.
            if (price > 9999999999999999.99m) throw PriceError("Giá sau điều chỉnh vượt giới hạn cho phép.");
            return price;
        }
        catch (OverflowException)
        {
            // Một giá trị quá lớn chỉ làm lỗi cặp hiện tại, không làm mất kết quả các shop còn lại.
            throw PriceError("Giá sau điều chỉnh vượt giới hạn cho phép.");
        }
    }

    private static void ValidatePairCount(int products, int accounts)
    {
        if (products == 0 || accounts == 0)
            throw new AppException(400, "Chọn ít nhất một sản phẩm và một cửa hàng.", "validation_error");
        if ((long)products * accounts > 500)
            throw new AppException(400, "Tối đa 500 cặp product × shop mỗi lần bulk.", "validation_error");
    }

    /// <summary>
    /// Push đa shop: mỗi (product, shop) một kết quả riêng — không có "thành công chung chung"
    /// khi một phần lỗi. Idempotent: SKU đã có listing chưa Ended trên store → SkippedDuplicate.
    /// </summary>
    public async Task<BulkCreateListingsResponse> BulkCreateAsync(User actor, BulkCreateListingsRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        ValidateVariantMode(request.VariantMode);
        var productIds = request.ProductIds.Distinct().ToList();
        var targets = request.Targets.GroupBy(t => t.EbayAccountId).Select(g => g.First()).ToList();
        ValidatePairCount(productIds.Count, targets.Count);

        var response = new BulkCreateListingsResponse();
        foreach (var productId in productIds)
        {
            foreach (var target in targets)
            {
                var item = new BulkCreateResultItem { ProductId = productId, EbayAccountId = target.EbayAccountId };
                try
                {
                    var created = await CreateCoreAsync(actor, new CreateListingRequest
                    {
                        VariantMode = request.VariantMode,
                        ProductId = productId,
                        EbayAccountId = target.EbayAccountId,
                        MarketplaceId = string.IsNullOrWhiteSpace(target.MarketplaceId) ? request.MarketplaceId : target.MarketplaceId,
                        CategoryId = string.IsNullOrWhiteSpace(target.CategoryId) ? request.CategoryId : target.CategoryId,
                        Quantity = target.Quantity,
                        ItemLocation = target.ItemLocation,
                        MerchantLocationKey = target.MerchantLocationKey,
                        FulfillmentPolicyId = target.FulfillmentPolicyId,
                        PaymentPolicyId = target.PaymentPolicyId,
                        ReturnPolicyId = target.ReturnPolicyId
                    }, target, cancellationToken, targets.IndexOf(target));
                    item.VariantTitle = created.Title;
                    item.VariantSource = created.VariantSource;
                    item.VariantWarning = created.VariantWarning;
                    item.Outcome = "Created";
                    item.ListingId = created.Id;
                    item.Sku = created.Sku;
                    item.StoreName = created.StoreName;
                    item.Price = created.Price;
                    item.Quantity = created.Quantity;
                    item.Currency = created.Currency;
                    item.CategoryId = created.CategoryId;
                    response.Created += 1;
                }
                catch (AppException ex) when (ex.ErrorCode == "duplicate_listing")
                {
                    item.Outcome = "SkippedDuplicate";
                    item.Message = "SKU đã có listing trên store này.";
                    response.Skipped += 1;
                }
                catch (AppException ex)
                {
                    item.Outcome = "Error";
                    item.Message = ex.Message;
                    response.Failed += 1;
                }

                response.Items.Add(item);
            }
        }

        _db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = actor.Id,
            Action = "listing.bulk_create",
            EntityType = nameof(Listing),
            EntityId = null,
            MetadataJson = System.Text.Json.JsonSerializer.Serialize(new
            {
                products = productIds.Count,
                shops = targets.Count,
                response.Created,
                response.Skipped,
                response.Failed
            }),
            CreatedAt = DateTimeOffset.UtcNow
        });
        await _db.SaveChangesAsync(cancellationToken);
        return response;
    }

    public async Task<ListingDto> QueuePublishAsync(User actor, Guid id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var listing = await LoadVisibleAsync(actor, id, cancellationToken);
        if (listing.Status is ListingStatus.Queued or ListingStatus.Publishing)
        {
            throw new AppException(409, "Listing đang trong hàng đợi hoặc đang đăng.", "listing_busy");
        }

        // Chỉ Draft/Failed được đăng (khớp đăng hàng loạt và nút trên UI). Published/Ended mà đặt lại Queued
        // sẽ lách guard của ListingPublishJob → ghi đè offer hoặc rao lại listing đã kết thúc (AUDIT 2026-11-04).
        if (listing.Status is not (ListingStatus.Draft or ListingStatus.Failed))
        {
            throw new AppException(409, $"Listing đang ở trạng thái {listing.Status}, chỉ đăng được bản nháp hoặc bản lỗi.", "invalid_state");
        }

        await ValidateForPublishAsync(listing, cancellationToken);

        listing.Status = ListingStatus.Queued;
        listing.LastError = null;
        listing.LastErrorRetryable = false;
        listing.UpdatedAt = DateTimeOffset.UtcNow;
        _db.AuditLogs.Add(Audit(actor.Id, "listing.publish", listing.Id));
        await _db.SaveChangesAsync(cancellationToken);
        _jobs.Enqueue<ListingPublishJob>(job => job.Execute(listing.Id));
        await NotifyAsync(listing, cancellationToken);
        return ListingDto.From(listing);
    }

    public Task<ListingDto> RetryAsync(User actor, Guid id, CancellationToken cancellationToken) =>
        QueuePublishAsync(actor, id, cancellationToken);

    public async Task<ListingDto> ReviseAsync(User actor, Guid id, ReviseListingRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var listing = await LoadVisibleAsync(actor, id, cancellationToken);
        if (listing.Status != ListingStatus.Published || string.IsNullOrWhiteSpace(listing.EbayOfferId))
        {
            throw new AppException(409, "Chỉ revise listing đã Published.", "invalid_state");
        }

        EnsureEnvironmentAllowed(listing);

        var nextPrice = listing.Price;
        var nextQuantity = listing.Quantity;
        var nextLocation = listing.ItemLocation;
        var nextFulfillment = listing.FulfillmentPolicyId;
        var nextPayment = listing.PaymentPolicyId;
        var nextReturn = listing.ReturnPolicyId;

        if (request.Price is decimal price)
        {
            if (price <= 0)
            {
                throw new AppException(400, "Giá phải lớn hơn 0.", "validation_error",
                    new Dictionary<string, string[]> { ["price"] = ["Giá phải lớn hơn 0."] });
            }

            nextPrice = price;
        }

        if (request.Quantity is int quantity)
        {
            if (quantity < 0)
            {
                throw new AppException(400, "Quantity không được âm.", "validation_error",
                    new Dictionary<string, string[]> { ["quantity"] = ["Quantity không được âm."] });
            }

            nextQuantity = quantity;
        }

        if (!string.IsNullOrWhiteSpace(request.ItemLocation)) nextLocation = request.ItemLocation.Trim();
        if (!string.IsNullOrWhiteSpace(request.FulfillmentPolicyId)) nextFulfillment = request.FulfillmentPolicyId.Trim();
        if (!string.IsNullOrWhiteSpace(request.PaymentPolicyId)) nextPayment = request.PaymentPolicyId.Trim();
        if (!string.IsNullOrWhiteSpace(request.ReturnPolicyId)) nextReturn = request.ReturnPolicyId.Trim();

        var token = await _accounts.GetValidAccessTokenAsync(listing.EbayAccount, cancellationToken);
        var started = DateTimeOffset.UtcNow;
        try
        {
            await _ebay.UpsertInventoryItemAsync(token, ToInventory(listing, nextQuantity), cancellationToken);
            await _ebay.UpdateOfferAsync(token, listing.EbayOfferId, ToOffer(listing, nextPrice, nextQuantity, nextFulfillment, nextPayment, nextReturn), cancellationToken);
            listing.Price = nextPrice;
            listing.Quantity = nextQuantity;
            listing.ItemLocation = nextLocation;
            listing.FulfillmentPolicyId = nextFulfillment;
            listing.PaymentPolicyId = nextPayment;
            listing.ReturnPolicyId = nextReturn;
            listing.LastSyncedAt = DateTimeOffset.UtcNow;
            listing.UpdatedAt = DateTimeOffset.UtcNow;
            _db.ListingOperationLogs.Add(Log(listing, "revise", started, 200, null, "Đã revise price/quantity."));
            _db.AuditLogs.Add(Audit(actor.Id, "listing.revise", listing.Id));
            await _db.SaveChangesAsync(cancellationToken);
            await NotifyAsync(listing, cancellationToken);
            return ListingDto.From(listing, includeLogs: true);
        }
        catch (EbaySellException ex)
        {
            _db.Entry(listing).State = EntityState.Unchanged;
            _db.ListingOperationLogs.Add(Log(listing, "revise", started, ex.HttpStatus, ex, ex.Message));
            await _db.SaveChangesAsync(cancellationToken);
            throw new AppException(502, "eBay không nhận revise. Kiểm tra log listing.", "ebay_revise_failed");
        }
    }

    public async Task<ListingDto> EndAsync(User actor, Guid id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var listing = await LoadVisibleAsync(actor, id, cancellationToken);
        if (listing.Status != ListingStatus.Published)
        {
            throw new AppException(409, "Chỉ kết thúc listing đang Published.", "invalid_state");
        }

        EnsureEnvironmentAllowed(listing);

        var started = DateTimeOffset.UtcNow;
        try
        {
            if (!string.IsNullOrWhiteSpace(listing.EbayOfferId))
            {
                var token = await _accounts.GetValidAccessTokenAsync(listing.EbayAccount, cancellationToken);
                await _ebay.WithdrawOfferAsync(token, listing.EbayOfferId, cancellationToken);
            }
        }
        catch (EbaySellException ex) when (ex.HttpStatus == 404 || (ex.Message?.Contains("ended", StringComparison.OrdinalIgnoreCase) ?? false))
        {
            _logger.LogInformation("Listing {Id} already ended on eBay", listing.Id);
        }

        listing.Status = ListingStatus.Ended;
        listing.EndedAt = DateTimeOffset.UtcNow;
        listing.EndedByUserId = actor.Id;
        listing.UpdatedAt = DateTimeOffset.UtcNow;
        _db.ListingOperationLogs.Add(Log(listing, "end", started, 200, null, "Đã kết thúc listing."));
        _db.AuditLogs.Add(Audit(actor.Id, "listing.end", listing.Id));
        await _db.SaveChangesAsync(cancellationToken);
        await NotifyAsync(listing, cancellationToken);
        return ListingDto.From(listing, includeLogs: true);
    }

    private static bool CanDelete(Listing listing) =>
        listing.Status is ListingStatus.Draft or ListingStatus.Failed
        && string.IsNullOrWhiteSpace(listing.EbayListingId);

    public async Task DeleteAsync(User actor, Guid id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var listing = await LoadVisibleAsync(actor, id, cancellationToken);
        if (!CanDelete(listing))
        {
            throw new AppException(
                409,
                "Chỉ xóa được bản nháp hoặc listing lỗi chưa lên eBay. Listing đã đăng hãy dùng thao tác Kết thúc.",
                "listing_not_deletable");
        }

        _db.Listings.Remove(listing);
        _db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = actor.Id,
            Action = "listing.delete",
            EntityType = nameof(Listing),
            EntityId = listing.Id.ToString(),
            MetadataJson = JsonSerializer.Serialize(new { listing.Sku, status = listing.Status.ToString() }),
            CreatedAt = DateTimeOffset.UtcNow
        });
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<BulkDeleteListingsResponse> BulkDeleteAsync(User actor, ListingIdsRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        if (request.ListingIds.Count > 200)
        {
            throw new AppException(400, "Tối đa 200 listing mỗi lần xóa hàng loạt.", "validation_error");
        }

        var listings = await LoadVisibleManyAsync(actor, request.ListingIds, cancellationToken);
        var deletable = listings.Where(CanDelete).ToList();
        var skipped = listings.Count - deletable.Count;
        if (deletable.Count > 0)
        {
            _db.Listings.RemoveRange(deletable);
        }

        _db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = actor.Id,
            Action = "listing.bulk_delete",
            EntityType = nameof(Listing),
            EntityId = null,
            MetadataJson = JsonSerializer.Serialize(new { requested = request.ListingIds.Count, deleted = deletable.Count, skipped }),
            CreatedAt = DateTimeOffset.UtcNow
        });
        await _db.SaveChangesAsync(cancellationToken);
        return new BulkDeleteListingsResponse { Deleted = deletable.Count, Skipped = skipped };
    }

    /// <summary>
    /// Chỉ cho đăng khi store cùng môi trường với máy chủ. Store Production chỉ đăng được khi
    /// ALLOW_EBAY_PRODUCTION=true (quyết định 2026-09-03). Ứng dụng không tự chuyển Production.
    /// </summary>
    public static string? EnvironmentPublishError(EbayAuthOptions options, string accountEnvironment)
    {
        var isProductionStore = string.Equals(accountEnvironment, "Production", StringComparison.OrdinalIgnoreCase);
        if (isProductionStore && !options.AllowProduction)
        {
            return "Store này là eBay Production nhưng máy chủ chưa bật ALLOW_EBAY_PRODUCTION. Không tự chuyển Production.";
        }

        if (!string.Equals(accountEnvironment, options.ResolvedEnvironment, StringComparison.OrdinalIgnoreCase))
        {
            return $"Store thuộc môi trường {accountEnvironment} nhưng máy chủ đang chạy {options.ResolvedEnvironment}. Kết nối lại store đúng môi trường trước khi đăng.";
        }

        return null;
    }

    /// <summary>Revise/End cũng ghi lên eBay → cùng cổng môi trường với đăng (AUDIT 2026-11-04).</summary>
    private void EnsureEnvironmentAllowed(Listing listing)
    {
        var error = EnvironmentPublishError(_authOptions, listing.EbayAccount.Environment);
        if (error is not null)
        {
            throw new AppException(409, error, "environment_mismatch");
        }
    }

    public async Task ValidateForPublishAsync(Listing listing, CancellationToken cancellationToken)
    {
        var errors = await CollectPublishErrorsAsync(listing, cancellationToken);
        if (errors.Count > 0)
        {
            throw new AppException(400, "Listing chưa đủ điều kiện đăng.", "validation_error", errors);
        }
    }

    /// <summary>
    /// Kiểm tra nhiều listing một lượt cho màn duyệt: trả về từng lỗi thay vì ném ở lỗi đầu tiên,
    /// để nhân viên thấy rõ listing nào sẵn sàng, listing nào thiếu gì trước khi bấm Đăng.
    /// </summary>
    public async Task<ListingCheckResponse> CheckAsync(User actor, ListingIdsRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var listings = await LoadVisibleManyAsync(actor, request.ListingIds, cancellationToken);
        var response = new ListingCheckResponse();
        foreach (var listing in listings)
        {
            var errors = listing.Status is ListingStatus.Draft or ListingStatus.Failed
                ? await CollectPublishErrorsAsync(listing, cancellationToken)
                : new Dictionary<string, string[]> { ["status"] = [$"Listing đang ở trạng thái {listing.Status}, không đăng lại được."] };
            var item = new ListingCheckItem
            {
                ListingId = listing.Id,
                Sku = listing.Sku,
                StoreName = listing.EbayAccount.StoreName ?? listing.EbayAccount.Username,
                Status = listing.Status.ToString(),
                Ready = errors.Count == 0,
                Errors = errors
            };
            if (item.Ready) response.Ready++; else response.NotReady++;
            response.Items.Add(item);
        }

        return response;
    }

    /// <summary>
    /// Đăng nhiều listing: mỗi listing kiểm tra riêng, sẵn sàng thì vào hàng đợi, thiếu thì báo lỗi riêng — không có
    /// "đăng thành công" chung khi một phần lỗi (SPEC 4.2). Vẫn chỉ chạy khi người bấm xác nhận, hệ thống không tự đăng.
    /// </summary>
    public async Task<BulkPublishResponse> BulkPublishAsync(User actor, ListingIdsRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        if (request.ListingIds.Count > 200)
        {
            throw new AppException(400, "Tối đa 200 listing mỗi lần đăng hàng loạt.", "validation_error");
        }

        var listings = await LoadVisibleManyAsync(actor, request.ListingIds, cancellationToken);
        var response = new BulkPublishResponse();
        foreach (var listing in listings)
        {
            var item = new BulkPublishResultItem
            {
                ListingId = listing.Id,
                Sku = listing.Sku,
                StoreName = listing.EbayAccount.StoreName ?? listing.EbayAccount.Username
            };
            if (listing.Status is not (ListingStatus.Draft or ListingStatus.Failed))
            {
                item.Outcome = "Skipped";
                item.Message = $"Đang ở trạng thái {listing.Status}.";
                response.Skipped++;
                response.Items.Add(item);
                continue;
            }

            var errors = await CollectPublishErrorsAsync(listing, cancellationToken);
            if (errors.Count > 0)
            {
                item.Outcome = "Error";
                item.Message = "Chưa đủ điều kiện đăng.";
                item.Errors = errors;
                response.Failed++;
                response.Items.Add(item);
                continue;
            }

            listing.Status = ListingStatus.Queued;
            listing.LastError = null;
            listing.LastErrorRetryable = false;
            listing.UpdatedAt = DateTimeOffset.UtcNow;
            _db.AuditLogs.Add(Audit(actor.Id, "listing.publish", listing.Id));
            item.Outcome = "Queued";
            response.Queued++;
            response.Items.Add(item);
        }

        _db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = actor.Id,
            Action = "listing.bulk_publish",
            EntityType = nameof(Listing),
            EntityId = null,
            MetadataJson = System.Text.Json.JsonSerializer.Serialize(new { requested = request.ListingIds.Count, response.Queued, response.Skipped, response.Failed }),
            CreatedAt = DateTimeOffset.UtcNow
        });
        await _db.SaveChangesAsync(cancellationToken);
        foreach (var item in response.Items.Where(i => i.Outcome == "Queued"))
        {
            var listingId = item.ListingId;
            _jobs.Enqueue<ListingPublishJob>(job => job.Execute(listingId));
            var listing = listings.First(l => l.Id == listingId);
            await NotifyAsync(listing, cancellationToken);
        }

        return response;
    }

    public async Task<Dictionary<string, string[]>> CollectPublishErrorsAsync(Listing listing, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        var environmentError = EnvironmentPublishError(_authOptions, listing.EbayAccount.Environment);
        if (environmentError is not null)
        {
            errors["environment"] = [environmentError];
        }

        if (listing.EbayAccount.Status != EbayAccountStatus.Active)
        {
            errors["ebayAccountId"] = ["Store phải Active và token còn refresh được."];
        }

        // Giới hạn theo Inventory API: SKU ≤ 50 ký tự, title ≤ 80, 1–24 ảnh https, mô tả bắt buộc cho offer, số lượng ≥ 1 mới lên được.
        if (listing.Sku.Length < 3) errors["sku"] = ["SKU phải từ 3 ký tự."];
        else if (listing.Sku.Length > 50) errors["sku"] = ["SKU eBay tối đa 50 ký tự."];
        if (ListingContent.EffectiveTitle(listing).Length is < 3 or > 80) errors["title"] = ["Title eBay nên từ 3 đến 80 ký tự."];
        if (listing.Quantity < 1) errors["quantity"] = ["Số lượng phải từ 1 để eBay cho đăng."];
        if (listing.Price <= 0) errors["price"] = ["Giá phải lớn hơn 0."];
        if (listing.Currency.Length != 3) errors["currency"] = ["Currency không hợp lệ."];
        else if (!string.Equals(listing.Currency, MarketplaceCurrency(listing.MarketplaceId), StringComparison.OrdinalIgnoreCase))
        {
            // Nháp cũ có thể mang tiền tệ nguồn; chặn trước khi đăng để không gửi nhầm đơn vị giá lên eBay.
            errors["currency"] = [$"Tiền tệ listing phải là {MarketplaceCurrency(listing.MarketplaceId)} theo marketplace."];
        }
        if (string.IsNullOrWhiteSpace(ListingContent.EffectiveDescription(listing))) errors["description"] = ["eBay bắt buộc có mô tả. Mở sản phẩm và viết hoặc duyệt mô tả AI."];
        if (ListingContent.EffectiveImages(listing).Count == 0) errors["images"] = ["Cần ít nhất một ảnh hợp lệ."];
        else if (ListingContent.EffectiveImages(listing).Count > 24) errors["images"] = ["eBay nhận tối đa 24 ảnh. Bớt ảnh trong sản phẩm."];
        else if (ListingContent.EffectiveImages(listing).Any(i => !i.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))) errors["images"] = ["Ảnh phải là đường dẫn https."];
        var unhosted = ListingContent.EffectiveImages(listing).Count(ImageProcessingService.IsUnhosted);
        if (unhosted > 0)
        {
            errors["images"] = [$"{unhosted} ảnh từ Extension chưa được rehost lên Cloudflare. Mở sản phẩm và bấm Thử xử lý lại trước khi đăng."];
        }
        if (string.IsNullOrWhiteSpace(listing.CategoryId)) errors["categoryId"] = ["Category bắt buộc."];
        if (string.IsNullOrWhiteSpace(listing.ItemLocation)) errors["itemLocation"] = ["Item location bắt buộc."];
        if (string.IsNullOrWhiteSpace(listing.FulfillmentPolicyId)) errors["fulfillmentPolicyId"] = ["Fulfillment policy bắt buộc."];
        if (string.IsNullOrWhiteSpace(listing.PaymentPolicyId)) errors["paymentPolicyId"] = ["Payment policy bắt buộc."];
        if (string.IsNullOrWhiteSpace(listing.ReturnPolicyId)) errors["returnPolicyId"] = ["Return policy bắt buộc."];
        var guard = ListingContent.TextGuard(listing.Product);
        if (guard.Violations(ListingContent.EffectiveTitle(listing)).Count > 0) errors["title"] = ["Tiêu đề không được chứa thông tin liên hệ ngoài eBay."];
        var descriptionIssues = guard.Violations(ListingContent.EffectiveDescription(listing));
        if (descriptionIssues.Count > 0) errors["description"] = descriptionIssues.ToArray();
        if (errors.ContainsKey("categoryId") || errors.ContainsKey("ebayAccountId") || errors.ContainsKey("environment"))
        {
            // Thiếu category hoặc store không dùng được thì không hỏi eBay nữa — tránh lỗi nối tiếp gây nhiễu.
            return errors;
        }

        try
        {
            var token = await _accounts.GetValidAccessTokenAsync(listing.EbayAccount, cancellationToken);
            // eBay chỉ nhận danh mục lá (25709 khi publish) — kiểm ở đây để nhân viên sửa trước khi bấm Đăng.
            var category = await _ebay.GetCategoryAsync(token, listing.MarketplaceId, listing.CategoryId, cancellationToken);
            if (category is null)
            {
                errors["categoryId"] = [$"Danh mục {listing.CategoryId} không có trên eBay {listing.MarketplaceId}. Dùng Gợi ý danh mục để chọn lại."];
                return errors;
            }
            if (!category.Leaf)
            {
                errors["categoryId"] = [$"Danh mục {listing.CategoryId} ({category.Name}) là danh mục cha, eBay chỉ nhận danh mục lá. Chọn danh mục con."];
                return errors;
            }
            var aspects = await _ebay.GetCategoryAspectsAsync(token, listing.MarketplaceId, listing.CategoryId, cancellationToken);
            var productVariants = await _db.ProductVariants.AsNoTracking()
                .Where(v => v.ProductId == listing.ProductId)
                .ToListAsync(cancellationToken);
            var missing = MissingRequiredAspects(listing.Product, aspects, productVariants).ToList();
            if (missing.Count > 0)
            {
                errors["aspects"] = [$"Thiếu required aspects: {string.Join(", ", missing)}. Mở sản phẩm → khối Item specifics."];
            }

            var setup = await _ebay.GetListingSetupAsync(token, listing.MarketplaceId, cancellationToken);
            ApplySetupErrors(listing, setup, errors);
        }
        catch (AppException ex) when (ex.ErrorCode == "ebay_reconnect_required")
        {
            errors["ebayAccountId"] = ["Store eBay cần kết nối lại."];
        }
        catch (EbaySellException)
        {
            errors["ebayAccountId"] = ["Không kiểm tra được policy/location trên eBay. Thử lại sau hoặc reconnect store."];
        }

        return errors;
    }

    public InventoryItemRequest ToInventory(Listing listing, int? quantity = null)
    {
        var aspects = listing.Product.Aspects
            .Where(a => !InternalSourceAspectNames.Contains(a.Name))
            .GroupBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Select(a => a.Value).ToArray(), StringComparer.OrdinalIgnoreCase);
        string? Single(params string[] names) => names
            .Select(name => aspects.TryGetValue(name, out var values) ? values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) : null)
            .FirstOrDefault(value => value is not null)?.Trim();
        static bool LooksLikeCode(string? value, int min, int max) =>
            value is not null && value.Length >= min && value.Length <= max && value.All(char.IsDigit);
        var upc = Single("UPC", "GTIN");
        var ean = Single("EAN");
        return new InventoryItemRequest
        {
            Sku = listing.Sku,
            Title = ListingContent.EffectiveTitle(listing),
            Description = ListingContent.EffectiveDescription(listing),
            ImageUrls = ListingContent.EffectiveImages(listing).Select(i => i.Url).ToList(),
            Aspects = aspects,
            Availability = quantity ?? listing.Quantity,
            MerchantLocationKey = listing.MerchantLocationKey,
            // Lấy từ item specifics đã crawl (Brand/MPN/UPC/EAN) — mã số chỉ gửi khi đúng dạng số 12–14 chữ số,
            // "Does not apply" hay chữ thì bỏ để eBay không từ chối cả inventory item.
            Brand = Single("Brand", "Brand Name"),
            Mpn = Single("MPN", "Model", "Model Number", "Item model number", "Manufacturer Part Number"),
            Upc = LooksLikeCode(upc, 12, 14) ? [upc!] : [],
            Ean = LooksLikeCode(ean, 13, 14) ? [ean!] : []
        };
    }

    public sealed record VariantPublishUnit(InventoryItemRequest Inventory, CreateOfferRequest Offer);
    public sealed record MultiVariationPublishPlan(InventoryItemGroupRequest Group, IReadOnlyList<VariantPublishUnit> Items);

    /// <summary>
    /// Dựng kế hoạch đăng nhóm nhiều biến thể (Color/Size) cho eBay Inventory Item Group khi sản phẩm có ≥ 2 biến thể
    /// còn hàng với ít nhất 1 chiều (Color hoặc Size) có từ 2 giá trị khác nhau trở lên. Trả null nếu nên đăng đơn 1 SKU.
    /// </summary>
    public MultiVariationPublishPlan? TryBuildMultiVariationPlan(Listing listing, IReadOnlyList<ProductVariant> variants)
    {
        if (variants.Count < 2) return null;
        var active = variants.Where(v => v.Quantity > 0).ToList();
        if (active.Count < 2) return null;

        var allHaveColor = active.All(v => !string.IsNullOrWhiteSpace(v.Color));
        var allHaveSize = active.All(v => !string.IsNullOrWhiteSpace(v.Size));
        var distinctColors = active.Select(v => v.Color.Trim()).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var distinctSizes = active.Select(v => v.Size.Trim()).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        var varyColor = allHaveColor && (distinctColors.Count >= 2 || (!allHaveSize || distinctSizes.Count <= 1));
        var varySize = allHaveSize && (distinctSizes.Count >= 2 || (!allHaveColor || distinctColors.Count <= 1));
        if ((!varyColor || distinctColors.Count < 2) && (!varySize || distinctSizes.Count < 2))
        {
            return null;
        }

        // Loại trùng tổ hợp biến thể (eBay từ chối nếu 2 SKU cùng tổ hợp Color+Size).
        var deduped = new List<ProductVariant>();
        var seenCombo = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var v in active)
        {
            var key = $"{(varyColor ? v.Color.Trim() : "")}|{(varySize ? v.Size.Trim() : "")}";
            if (seenCombo.Add(key)) deduped.Add(v);
        }
        if (deduped.Count < 2) return null;

        var baseInventory = ToInventory(listing);
        var baseOffer = ToOffer(listing);
        var productImages = baseInventory.ImageUrls.Where(u => u.StartsWith("https://", StringComparison.OrdinalIgnoreCase)).Take(12).ToList();
        if (productImages.Count == 0) return null;

        var varyingNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var specs = new List<VariationSpecification>();
        if (varyColor)
        {
            varyingNames.Add("Color");
            var values = deduped.Select(v => v.Color.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            specs.Add(new VariationSpecification { Name = "Color", Values = values });
        }
        if (varySize)
        {
            varyingNames.Add("Size");
            var values = deduped.Select(v => v.Size.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            specs.Add(new VariationSpecification { Name = "Size", Values = values });
        }

        // Thuộc tính chung của nhóm: bỏ các chiều biến thiên (Color/Size) và bỏ nhãn nội bộ nguồn (ASIN...).
        var sharedAspects = baseInventory.Aspects
            .Where(pair => !varyingNames.Contains(pair.Key) && !InternalSourceAspectNames.Contains(pair.Key))
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase);

        // Nếu màu thay đổi ảnh, mọi SKU cùng 1 màu PHẢI dùng đúng 1 danh sách ảnh (luật eBay 25713).
        var imagesByColor = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        var distinctColorPrimaryImages = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (varyColor)
        {
            foreach (var color in specs.First(s => s.Name == "Color").Values)
            {
                var firstVariantImg = deduped
                    .Where(v => string.Equals(v.Color.Trim(), color, StringComparison.OrdinalIgnoreCase))
                    .Select(v => v.ImageUrl?.Trim())
                    .FirstOrDefault(u => !string.IsNullOrWhiteSpace(u) && u.StartsWith("https://", StringComparison.OrdinalIgnoreCase));
                if (!string.IsNullOrWhiteSpace(firstVariantImg))
                {
                    distinctColorPrimaryImages.Add(firstVariantImg);
                    var merged = new List<string> { firstVariantImg };
                    foreach (var img in productImages)
                    {
                        if (!merged.Contains(img, StringComparer.OrdinalIgnoreCase) && merged.Count < 12) merged.Add(img);
                    }
                    imagesByColor[color] = merged;
                }
                else
                {
                    imagesByColor[color] = productImages;
                }
            }
        }
        var imageVariesByColor = varyColor && distinctColorPrimaryImages.Count >= 2;

        // Chỉ dùng giá riêng của biến thể khi tiền tệ sản phẩm khớp tiền tệ listing (tránh gửi nhầm giá VND lên listing USD).
        var useVariantPrices = string.Equals(listing.Product.Currency, listing.Currency, StringComparison.OrdinalIgnoreCase);
        var seenSkus = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { listing.Sku };
        var units = new List<VariantPublishUnit>(deduped.Count);

        for (var i = 0; i < deduped.Count; i++)
        {
            var v = deduped[i];
            var suffixRaw = new string(v.Sku.Where(c => char.IsLetterOrDigit(c) || c == '-').ToArray()).ToUpperInvariant();
            if (suffixRaw.StartsWith("AMZ-", StringComparison.OrdinalIgnoreCase)) suffixRaw = suffixRaw[4..];
            var basePrefix = listing.Sku.Length > 34 ? listing.Sku[..34].TrimEnd('-') : listing.Sku;
            var candidateSku = suffixRaw.Length > 0 ? $"{basePrefix}-{suffixRaw}" : $"{basePrefix}-V{i + 1:D2}";
            if (candidateSku.Length > 50) candidateSku = candidateSku[..50].TrimEnd('-');
            var childSku = candidateSku;
            var n = 1;
            while (!seenSkus.Add(childSku))
            {
                childSku = $"{candidateSku[..Math.Min(45, candidateSku.Length)]}-{n++}";
            }

            var childAspects = new Dictionary<string, string[]>(sharedAspects, StringComparer.OrdinalIgnoreCase);
            if (varyColor) childAspects["Color"] = [v.Color.Trim()];
            if (varySize) childAspects["Size"] = [v.Size.Trim()];

            var childImages = imageVariesByColor
                ? imagesByColor[v.Color.Trim()]
                : productImages;

            var childPrice = useVariantPrices && v.SalePrice > 0m ? v.SalePrice : baseOffer.Price;
            var childInv = new InventoryItemRequest
            {
                Sku = childSku,
                Title = baseInventory.Title,
                Description = baseInventory.Description,
                ImageUrls = childImages,
                Aspects = childAspects,
                Condition = baseInventory.Condition,
                Availability = v.Quantity,
                MerchantLocationKey = baseInventory.MerchantLocationKey,
                Brand = baseInventory.Brand,
                Mpn = baseInventory.Mpn,
                Upc = baseInventory.Upc,
                Ean = baseInventory.Ean,
            };
            var childOffer = new CreateOfferRequest
            {
                Sku = childSku,
                MarketplaceId = baseOffer.MarketplaceId,
                CategoryId = baseOffer.CategoryId,
                Price = childPrice,
                Currency = baseOffer.Currency,
                Quantity = v.Quantity,
                ListingDescription = baseOffer.ListingDescription,
                MerchantLocationKey = baseOffer.MerchantLocationKey,
                FulfillmentPolicyId = baseOffer.FulfillmentPolicyId,
                PaymentPolicyId = baseOffer.PaymentPolicyId,
                ReturnPolicyId = baseOffer.ReturnPolicyId,
                Format = baseOffer.Format,
            };
            units.Add(new VariantPublishUnit(childInv, childOffer));
        }

        var group = new InventoryItemGroupRequest
        {
            InventoryItemGroupKey = listing.Sku,
            Title = baseInventory.Title,
            Description = baseInventory.Description ?? baseInventory.Title,
            ImageUrls = productImages,
            Aspects = sharedAspects,
            VariantSkus = units.Select(u => u.Inventory.Sku).ToList(),
            Specifications = specs,
            AspectsImageVariesBy = imageVariesByColor ? ["Color"] : [],
        };

        return new MultiVariationPublishPlan(group, units);
    }

    public CreateOfferRequest ToOffer(
        Listing listing,
        decimal? price = null,
        int? quantity = null,
        string? fulfillmentPolicyId = null,
        string? paymentPolicyId = null,
        string? returnPolicyId = null) => new()
    {
        Sku = listing.Sku,
        MarketplaceId = listing.MarketplaceId,
        CategoryId = listing.CategoryId,
        Price = price ?? listing.Price,
        Currency = listing.Currency,
        Quantity = quantity ?? listing.Quantity,
        ListingDescription = ListingContent.EffectiveDescription(listing) ?? ListingContent.EffectiveTitle(listing),
        MerchantLocationKey = listing.MerchantLocationKey,
        FulfillmentPolicyId = fulfillmentPolicyId ?? listing.FulfillmentPolicyId,
        PaymentPolicyId = paymentPolicyId ?? listing.PaymentPolicyId,
        ReturnPolicyId = returnPolicyId ?? listing.ReturnPolicyId
    };

    public async Task NotifyAsync(Listing listing, CancellationToken cancellationToken) =>
        await _realtime.ListingUpdated(listing.TeamId, ListingDto.From(listing), cancellationToken);

    private static void ApplySetupErrors(Listing listing, EbayListingSetup setup, Dictionary<string, string[]> errors)
    {
        var enabledLocations = setup.Locations.Where(l => l.Enabled).ToList();
        if (enabledLocations.Count == 0)
        {
            errors["merchantLocationKey"] = ["Store chưa có inventory location ENABLED. Tạo location trên eBay Seller Hub Sandbox."];
        }
        else if (!enabledLocations.Any(l => string.Equals(l.Id, listing.MerchantLocationKey, StringComparison.OrdinalIgnoreCase)))
        {
            errors["merchantLocationKey"] = ["Location không thuộc store này hoặc đã bị tắt."];
        }

        RequirePolicy(errors, "fulfillmentPolicyId", listing.FulfillmentPolicyId, setup.FulfillmentPolicies, "Fulfillment policy");
        RequirePolicy(errors, "paymentPolicyId", listing.PaymentPolicyId, setup.PaymentPolicies, "Payment policy");
        RequirePolicy(errors, "returnPolicyId", listing.ReturnPolicyId, setup.ReturnPolicies, "Return policy");
    }

    private static void RequirePolicy(
        Dictionary<string, string[]> errors,
        string field,
        string selectedId,
        IReadOnlyList<EbayNamedOption> options,
        string label)
    {
        if (options.Count == 0)
        {
            errors[field] = [$"{label} chưa có trên store. Tạo trên eBay Seller Hub Sandbox rồi chọn lại."];
            return;
        }

        if (!options.Any(p => string.Equals(p.Id, selectedId, StringComparison.OrdinalIgnoreCase)))
        {
            errors[field] = [$"{label} không thuộc store/marketplace này."];
        }
    }

    public static ListingOperationLog Log(
        Listing listing,
        string operation,
        DateTimeOffset started,
        int? httpStatus,
        EbaySellException? error,
        string message) => new()
    {
        Id = Guid.NewGuid(),
        ListingId = listing.Id,
        EbayAccountId = listing.EbayAccountId,
        Operation = operation,
        CorrelationId = listing.CorrelationId,
        HttpStatus = httpStatus,
        EbayErrorCode = error?.ErrorId,
        EbayErrorDomain = error?.Domain,
        Field = error?.Field,
        Attempt = listing.AttemptCount,
        Message = message.Length > 500 ? message[..500] : message,
        StartedAt = started,
        CompletedAt = DateTimeOffset.UtcNow
    };

    private async Task<string> ResolveCategoryAsync(Product product, string? requested, CancellationToken cancellationToken)
    {
        var category = requested?.Trim() ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(category))
        {
            return category;
        }

        // Danh mục đã chọn riêng cho sản phẩm cụ thể hơn mặc định của template.
        if (!string.IsNullOrWhiteSpace(product.CategoryId)) return product.CategoryId.Trim();

        if (product.ListingTemplateId is Guid templateId)
        {
            var template = product.ListingTemplate
                ?? await _db.ListingTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == templateId, cancellationToken);
            if (!string.IsNullOrWhiteSpace(template?.DefaultCategoryId))
            {
                return template.DefaultCategoryId.Trim();
            }
        }

        return string.Empty;
    }

    private IQueryable<Listing> Visible(User actor)
    {
        var query = _db.Listings.AsQueryable();
        if (actor.Role == UserRole.SystemAdmin) return query;
        if (actor.Role is UserRole.TeamAdmin or UserRole.Accountant)
        {
            return actor.TeamId is null ? query.Where(_ => false) : query.Where(l => l.TeamId == actor.TeamId);
        }

        return query.Where(l => l.EbayAccount.Assignments.Any(a => a.UserId == actor.Id));
    }

    private async Task<List<Listing>> LoadVisibleManyAsync(User actor, List<Guid> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.Distinct().ToList();
        if (wanted.Count == 0)
        {
            throw new AppException(400, "Chọn ít nhất một listing.", "validation_error");
        }

        var listings = await Visible(actor)
            .Include(l => l.Product).ThenInclude(p => p.Images)
            .Include(l => l.Product).ThenInclude(p => p.Aspects)
            .Include(l => l.EbayAccount).ThenInclude(a => a.Assignments)
            .Where(l => wanted.Contains(l.Id))
            .ToListAsync(cancellationToken);
        // Giữ đúng thứ tự người dùng chọn để bảng kết quả khớp bảng đã tick.
        return wanted.Select(id => listings.FirstOrDefault(l => l.Id == id)).Where(l => l is not null).Select(l => l!).ToList();
    }

    private async Task<Listing> LoadVisibleAsync(User actor, Guid id, CancellationToken cancellationToken)
    {
        var listing = await Visible(actor)
            .Include(l => l.Product).ThenInclude(p => p.Images)
            .Include(l => l.Product).ThenInclude(p => p.Aspects)
            .Include(l => l.EbayAccount).ThenInclude(a => a.Assignments)
            .Include(l => l.Logs)
            .FirstOrDefaultAsync(l => l.Id == id, cancellationToken);
        if (listing is null)
        {
            throw new AppException(404, "Không tìm thấy listing.", "not_found");
        }

        return listing;
    }

    private IQueryable<Product> VisibleProducts(User actor) => actor.Role == UserRole.SystemAdmin
        ? _db.Products : _db.Products.Where(p => p.TeamId == actor.TeamId);

    private async Task<Product> LoadProductAsync(User actor, Guid id, CancellationToken cancellationToken)
    {
        var product = await VisibleProducts(actor).Include(p => p.Images).Include(p => p.Aspects).Include(p => p.ListingTemplate)
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (product is null)
        {
            throw new AppException(404, "Không tìm thấy sản phẩm.", "not_found");
        }

        return product;
    }

    private async Task<EbayAccount> LoadAccountAsync(User actor, Guid id, CancellationToken cancellationToken)
    {
        var account = await _accounts.VisibleAccounts(actor)
            .FirstOrDefaultAsync(a => a.Id == id, cancellationToken);
        if (account is null)
        {
            throw new AppException(404, "Không tìm thấy eBay store.", "not_found");
        }

        return account;
    }

    private static AuditLog Audit(Guid userId, string action, Guid listingId) => new()
    {
        Id = Guid.NewGuid(),
        ActorUserId = userId,
        Action = action,
        EntityType = nameof(Listing),
        EntityId = listingId.ToString(),
        CreatedAt = DateTimeOffset.UtcNow
    };
}

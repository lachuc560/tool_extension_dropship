using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Common.Catalog;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Common.Http;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Products;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EbayManager.Api.Features.CsvStudio;

public sealed record CsvStudioSyncItem(
    string CsvStudioId,
    Guid SourceProductId,
    Guid ProductId,
    string Sku,
    string Title,
    bool Created);

public sealed record CsvStudioSyncSummary(
    int Synced,
    int Created,
    int Updated,
    int Skipped,
    List<CsvStudioSyncItem> Items);

public sealed record CsvStudioIngestSyncResult(
    int Synced,
    Guid? PrimaryProductId);

/// <summary>
/// Đồng bộ sản phẩm crawl từ CSV Studio Crawler vào Kho sản phẩm Dropship (PostgreSQL):
/// - Giữ nguyên dữ liệu crawl thật, không bịa giá/UPC/MPN/thông số.
/// - Không tự duyệt hay tự đăng eBay (Status = Draft, ContentReviewedAt = null).
/// - Ảnh đã đưa lên Cloudflare R2 được đánh dấu sẵn Cloudflare để tránh upload trùng.
/// - Chống trùng theo Fingerprint trong (TeamId, Channel = Dropship) và giữ nguyên phần người dùng đã sửa tay.
/// </summary>
public class CsvStudioDropshipSyncService
{
    private readonly AppDbContext _db;
    private readonly IHttpClientFactory _httpFactory;
    private readonly CsvStudioOptions _options;
    private readonly IHostEnvironment _environment;
    private readonly IBackgroundJobClient _jobs;
    private readonly IConfiguration _configuration;
    private readonly ILogger<CsvStudioDropshipSyncService> _logger;

    public CsvStudioDropshipSyncService(
        AppDbContext db,
        IHttpClientFactory httpFactory,
        IOptions<CsvStudioOptions> options,
        IHostEnvironment environment,
        IBackgroundJobClient jobs,
        IConfiguration configuration,
        ILogger<CsvStudioDropshipSyncService> logger)
    {
        _db = db;
        _httpFactory = httpFactory;
        _options = options.Value;
        _environment = environment;
        _jobs = jobs;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<CsvStudioIngestSyncResult> SyncFromIngestResponseAsync(
        User actor,
        Guid teamId,
        string upstreamPath,
        string responsePayload,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(responsePayload))
        {
            return new CsvStudioIngestSyncResult(0, null);
        }

        if (actor.Role == UserRole.Accountant || !AccessRules.CanAccessTeam(actor, teamId))
        {
            return new CsvStudioIngestSyncResult(0, null);
        }

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(responsePayload);
        }
        catch (JsonException)
        {
            return new CsvStudioIngestSyncResult(0, null);
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return new CsvStudioIngestSyncResult(0, null);
            }

            var studioProducts = new List<JsonElement>();
            if (root.TryGetProperty("product", out var singleProduct) && singleProduct.ValueKind == JsonValueKind.Object)
            {
                studioProducts.Add(singleProduct);
            }
            else if (root.TryGetProperty("results", out var batchResults) && batchResults.ValueKind == JsonValueKind.Array)
            {
                foreach (var entry in batchResults.EnumerateArray())
                {
                    if (entry.ValueKind == JsonValueKind.Object
                        && entry.TryGetProperty("product", out var itemProduct)
                        && itemProduct.ValueKind == JsonValueKind.Object)
                    {
                        studioProducts.Add(itemProduct);
                    }
                }
            }
            else if (upstreamPath.Equals("/api/ingest/records", StringComparison.OrdinalIgnoreCase)
                && root.TryGetProperty("products", out var summaries)
                && summaries.ValueKind == JsonValueKind.Array)
            {
                var ids = new List<string>();
                foreach (var summary in summaries.EnumerateArray())
                {
                    var id = ReadString(summary, "id");
                    if (!string.IsNullOrWhiteSpace(id)) ids.Add(id);
                }

                if (ids.Count > 0)
                {
                    var fetched = await FetchStudioProductsByIdsAsync(actor, teamId, ids, cancellationToken);
                    var synced = 0;
                    Guid? firstId = null;
                    foreach (var fetchedDoc in fetched)
                    {
                        using (fetchedDoc)
                        {
                            var item = await UpsertProductAsync(actor, teamId, fetchedDoc.RootElement, cancellationToken);
                            if (item is not null)
                            {
                                synced++;
                                firstId ??= item.ProductId;
                            }
                        }
                    }

                    return new CsvStudioIngestSyncResult(synced, firstId);
                }
            }

            var count = 0;
            Guid? primaryProductId = null;
            foreach (var prod in studioProducts)
            {
                var item = await UpsertProductAsync(actor, teamId, prod, cancellationToken);
                if (item is not null)
                {
                    count++;
                    primaryProductId ??= item.ProductId;
                }
            }

            return new CsvStudioIngestSyncResult(count, primaryProductId);
        }
    }

    public async Task<CsvStudioSyncSummary> SyncAllFromStudioAsync(
        User actor,
        Guid? requestedTeamId,
        CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var teamId = await ResolveTeamIdAsync(actor, requestedTeamId, cancellationToken);

        var client = _httpFactory.CreateClient(CsvStudioOptions.HttpClientName);
        var baseUrl = (_options.BaseUrl ?? "http://127.0.0.1:8790").TrimEnd('/');
        using var req = new HttpRequestMessage(HttpMethod.Get, new Uri($"{baseUrl}/api/products", UriKind.Absolute));
        req.Headers.TryAddWithoutValidation(CsvStudioOptions.InternalSecretHeader, _options.InternalSecret);
        req.Headers.TryAddWithoutValidation(CsvStudioOptions.RoleHeader, "admin");
        req.Headers.TryAddWithoutValidation(CsvStudioOptions.UserHeader, actor.Email);
        req.Headers.TryAddWithoutValidation(CsvStudioOptions.OwnerHeader, actor.Id.ToString());
        req.Headers.TryAddWithoutValidation(CsvStudioOptions.TeamHeader, teamId.ToString());
        req.Headers.TryAddWithoutValidation(CsvStudioOptions.ScopeHeader, actor.Role == UserRole.SystemAdmin ? "all" : actor.Role == UserRole.TeamAdmin ? "team" : "own");

        HttpResponseMessage res;
        try
        {
            res = await client.SendAsync(req, HttpCompletionOption.ResponseContentRead, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new AppException(503, "Dịch vụ Tool lấy dữ liệu (CSV Studio) chưa chạy.", "csv_studio_unavailable");
        }

        using (res)
        {
            if (!res.IsSuccessStatusCode)
            {
                throw new AppException(502, "Không đọc được danh sách sản phẩm từ Tool lấy dữ liệu.", "csv_studio_error");
            }

            var payload = await res.Content.ReadAsStringAsync(cancellationToken);
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(payload) ? "{}" : payload);
            if (!doc.RootElement.TryGetProperty("products", out var productsEl) || productsEl.ValueKind != JsonValueKind.Array)
            {
                return new CsvStudioSyncSummary(0, 0, 0, 0, []);
            }

            var items = new List<CsvStudioSyncItem>();
            var created = 0;
            var updated = 0;
            var skipped = 0;

            foreach (var prod in productsEl.EnumerateArray())
            {
                if (prod.ValueKind != JsonValueKind.Object)
                {
                    skipped++;
                    continue;
                }

                try
                {
                    var synced = await UpsertProductAsync(actor, teamId, prod, cancellationToken);
                    if (synced is null)
                    {
                        skipped++;
                        continue;
                    }

                    items.Add(synced);
                    if (synced.Created) created++;
                    else updated++;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Could not sync CSV Studio product {Id} into Dropship", ReadString(prod, "id"));
                    skipped++;
                }
            }

            return new CsvStudioSyncSummary(items.Count, created, updated, skipped, items);
        }
    }

    public static string InjectDropshipProductId(string responsePayload, Guid productId)
    {
        try
        {
            var node = JsonNode.Parse(responsePayload);
            if (node is JsonObject obj)
            {
                obj["dropshipProductId"] = productId.ToString();
                return obj.ToJsonString();
            }
        }
        catch (JsonException)
        {
            // Giữ nguyên JSON gốc nếu không parse được.
        }

        return responsePayload;
    }

    private async Task<CsvStudioSyncItem?> UpsertProductAsync(
        User actor,
        Guid teamId,
        JsonElement studioProduct,
        CancellationToken cancellationToken)
    {
        var csvStudioId = ReadString(studioProduct, "id") ?? string.Empty;
        var sourceUrl = (ReadString(studioProduct, "source_url") ?? ReadString(studioProduct, "url") ?? string.Empty).Trim();
        var resolveDns = !_environment.IsEnvironment("Testing");
        if (sourceUrl.Length == 0 || sourceUrl.Length > 2000 || !UrlSafety.TryValidatePublicHttps(sourceUrl, resolveDns, out _, out _))
        {
            return null;
        }

        var sourceSite = ReadString(studioProduct, "source_site");
        var canonicalSource = SourceCatalog.InferDropshipSource(sourceSite, sourceUrl);

        var sourceProductId = (ReadString(studioProduct, "source_product_id") ?? csvStudioId).Trim();
        if (string.IsNullOrWhiteSpace(sourceProductId))
        {
            sourceProductId = DeriveSourceProductId(sourceUrl);
        }

        if (sourceProductId.Length > 120)
        {
            sourceProductId = sourceProductId[..120];
        }

        var edits = studioProduct.TryGetProperty("edits", out var editsEl) && editsEl.ValueKind == JsonValueKind.Object
            ? editsEl
            : (JsonElement?)null;

        var rawTitle = (ReadString(edits, "title") ?? ReadString(studioProduct, "title") ?? string.Empty).Trim();
        if (rawTitle.Length < 3)
        {
            return null;
        }

        var sourceTitle = rawTitle.Length > 500 ? rawTitle[..500].Trim() : rawTitle;
        var productTitle = sourceTitle.Length > 80 ? sourceTitle[..80].Trim() : sourceTitle;

        var description = (ReadString(edits, "description") ?? ReadString(studioProduct, "description"))?.Trim();
        if (description is { Length: > 50_000 })
        {
            description = description[..50_000];
        }

        var currency = (ReadString(studioProduct, "currency") ?? "USD").Trim().ToUpperInvariant();
        if (currency.Length != 3) currency = "USD";

        var costPrice = ReadPositiveDecimal(studioProduct, "price");
        var salePrice = await ComputeSalePriceAsync(teamId, canonicalSource, currency, costPrice, cancellationToken);
        var quantity = ComputeQuantity(studioProduct);

        var rawImages = ReadStringList(studioProduct, "images");
        var originalImages = ReadStringList(studioProduct, "originalImages");
        var sanitizedImages = UrlSafety.SanitizeImageUrls(rawImages, resolveDns, out _)
            .Where(u => u.Length <= 2000)
            .ToList();
        if (sanitizedImages.Count == 0 && originalImages.Count > 0)
        {
            sanitizedImages = UrlSafety.SanitizeImageUrls(originalImages, resolveDns, out _)
                .Where(u => u.Length <= 2000)
                .ToList();
        }

        if (sanitizedImages.Count == 0)
        {
            return null;
        }

        var hostedBaseUrls = ConfiguredHostedBases();
        var imageEntries = new List<(string Url, string OriginalUrl, string Processing)>(sanitizedImages.Count);
        for (var i = 0; i < sanitizedImages.Count; i++)
        {
            var url = sanitizedImages[i];
            var orig = i < originalImages.Count && originalImages[i].Length <= 2000 ? originalImages[i] : url;
            var hosted = IsHostedCloudflareUrl(url, hostedBaseUrls);
            imageEntries.Add((url, orig, hosted ? ImageProcessingService.ProcessingCloudflare : ImageProcessingService.ProcessingPending));
        }

        var allImagesHosted = imageEntries.All(e => e.Processing == ImageProcessingService.ProcessingCloudflare);
        var aspects = ExtractAspects(studioProduct);
        var categoryId = ReadVerifiedCategoryId(edits);
        var autoTags = ProductAutoTagger.Build(
            categoryName: ReadString(edits, "ebayCategoryName"),
            categoryPath: ReadString(edits, "ebayCategoryPath"),
            breadcrumb: ReadStringList(studioProduct, "breadcrumb"),
            brand: ReadString(studioProduct, "brand"),
            aspects: aspects,
            currency: currency);
        var variantsJson = studioProduct.TryGetProperty("variants", out var variantsEl)
            && variantsEl.ValueKind is JsonValueKind.Array or JsonValueKind.Object
            ? variantsEl.GetRawText()
            : null;
        var rawMetaJson = BuildRawMetadataJson(studioProduct, edits, csvStudioId, sourceSite);
        var fingerprint = Fingerprint(canonicalSource, sourceProductId, sourceUrl);
        var now = DateTimeOffset.UtcNow;
        var pricing = currency == "USD"
            ? await _db.TeamPricingSettings.AsNoTracking().FirstOrDefaultAsync(x => x.TeamId == teamId, cancellationToken)
            : null;

        // Tôn trọng bộ lọc theo từng nhân viên (Employee chỉ cập nhật snapshot/sản phẩm thuộc phạm vi mình thấy).
        var existingSource = await _db.SourceProducts
            .Where(s => s.TeamId == teamId && s.Channel == CatalogChannel.Dropship && s.Fingerprint == fingerprint)
            .OrderByDescending(s => s.UpdatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (existingSource is not null && existingSource.ProductId is Guid existingProductId)
        {
            var existingProduct = await _db.Products
                .Include(p => p.Images)
                .Include(p => p.Aspects)
                .FirstOrDefaultAsync(p => p.Id == existingProductId && p.TeamId == teamId, cancellationToken);

            if (existingProduct is not null)
            {
                existingSource.Title = sourceTitle;
                existingSource.Description = description;
                if (costPrice.HasValue) existingSource.Price = costPrice.Value;
                existingSource.Currency = currency;
                existingSource.ImagesJson = JsonSerializer.Serialize(sanitizedImages);
                existingSource.VariantsJson = variantsJson;
                existingSource.ItemSpecificsJson = JsonSerializer.Serialize(aspects);
                existingSource.RawJson = rawMetaJson;
                existingSource.UpdatedAt = now;

                if (!existingProduct.HasUserEdits)
                {
                    existingProduct.Title = productTitle;
                    existingProduct.Description = description;
                    if (costPrice.HasValue)
                    {
                        existingProduct.CostPrice = costPrice.Value;
                        existingProduct.SalePrice = salePrice;
                    }
                    existingProduct.Currency = currency;
                    existingProduct.Quantity = quantity;
                    var existingTags = ProductService.ParseStringList(existingProduct.TagsJson);
                    if (existingTags.Count == 0 && autoTags.Count > 0)
                    {
                        existingProduct.TagsJson = JsonSerializer.Serialize(autoTags);
                    }
                    else if (currency == "USD" && existingTags.Any(ProductAutoTagger.IsCurrencyWarningTag))
                    {
                        var cleanedTags = existingTags.Where(tag => !ProductAutoTagger.IsCurrencyWarningTag(tag)).ToList();
                        existingProduct.TagsJson = JsonSerializer.Serialize(cleanedTags);
                    }
                }

                if (string.IsNullOrWhiteSpace(existingProduct.CategoryId) && !string.IsNullOrWhiteSpace(categoryId))
                {
                    existingProduct.CategoryId = categoryId;
                }

                if (!existingProduct.HasUserEdits || existingProduct.Images.Count < imageEntries.Count)
                {
                    _db.ProductImages.RemoveRange(existingProduct.Images);
                    existingProduct.Images.Clear();
                    for (var i = 0; i < imageEntries.Count; i++)
                    {
                        var entry = imageEntries[i];
                        _db.ProductImages.Add(new ProductImage
                        {
                            Id = Guid.NewGuid(),
                            ProductId = existingProduct.Id,
                            Url = entry.Url,
                            OriginalUrl = entry.OriginalUrl,
                            Processing = entry.Processing,
                            SortOrder = i,
                        });
                    }

                    existingProduct.ImageProcessingStatus = allImagesHosted ? ProcessingStatus.Ready : ProcessingStatus.Pending;
                    if (allImagesHosted) existingProduct.ImageProcessingError = null;
                }

                var existingAspectNames = existingProduct.Aspects
                    .Select(a => a.Name)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                var nextSort = existingProduct.Aspects.Select(a => a.SortOrder).DefaultIfEmpty(-1).Max() + 1;
                foreach (var pair in aspects)
                {
                    if (existingAspectNames.Contains(pair.Key)) continue;
                    _db.ProductAspects.Add(new ProductAspect
                    {
                        Id = Guid.NewGuid(),
                        ProductId = existingProduct.Id,
                        Name = pair.Key,
                        Value = pair.Value,
                        Source = "crawl",
                        SortOrder = nextSort++,
                    });
                }

                var crawledVariants = ExtractProductVariants(
                    studioProduct, existingProduct.Id, existingProduct.Sku, canonicalSource, currency, costPrice, salePrice, pricing, resolveDns, now);
                if (crawledVariants.Count > 0)
                {
                    var existingVariants = await _db.ProductVariants
                        .Where(v => v.ProductId == existingProduct.Id)
                        .ToListAsync(cancellationToken);
                    // Chỉ ghi lại biến thể khi người dùng chưa sửa tay hoặc sản phẩm chưa có ma trận biến thể nào.
                    if (!existingProduct.HasUserEdits || existingVariants.Count == 0)
                    {
                        if (existingVariants.Count > 0)
                        {
                            _db.ProductVariants.RemoveRange(existingVariants);
                        }
                        _db.ProductVariants.AddRange(crawledVariants);
                    }
                }

                existingProduct.UpdatedAt = now;
                await _db.SaveChangesAsync(cancellationToken);

                if (!allImagesHosted)
                {
                    TryEnqueueImageEnrichment(existingProduct.Id);
                }

                return new CsvStudioSyncItem(csvStudioId, existingSource.Id, existingProduct.Id, existingProduct.Sku, existingProduct.Title, Created: false);
            }
        }

        var source = new SourceProduct
        {
            Id = Guid.NewGuid(),
            TeamId = teamId,
            ImportedByUserId = actor.Id,
            Channel = CatalogChannel.Dropship,
            PodKind = PodKind.None,
            Source = canonicalSource,
            SourceProductId = sourceProductId,
            SourceUrl = sourceUrl,
            Title = sourceTitle,
            Description = description,
            Price = costPrice ?? 0m,
            Currency = currency,
            ImagesJson = JsonSerializer.Serialize(sanitizedImages),
            VariantsJson = variantsJson,
            ItemSpecificsJson = JsonSerializer.Serialize(aspects),
            RawJson = rawMetaJson,
            Fingerprint = fingerprint,
            CreatedAt = now,
            UpdatedAt = now,
        };

        var sku = await UniqueSkuAsync(teamId, canonicalSource, sourceProductId, cancellationToken);
        var product = new Product
        {
            Id = Guid.NewGuid(),
            TeamId = teamId,
            SourceProductId = source.Id,
            AssigneeUserId = actor.Id,
            TagsJson = JsonSerializer.Serialize(autoTags),
            Channel = CatalogChannel.Dropship,
            PodKind = PodKind.None,
            CategoryId = categoryId,
            MarketplaceId = "EBAY_US",
            Sku = sku,
            Title = productTitle,
            Description = description,
            CostPrice = costPrice,
            SalePrice = salePrice,
            Currency = currency,
            Quantity = quantity,
            Status = ProductStatus.Draft,
            HasUserEdits = false,
            ImageProcessingStatus = allImagesHosted ? ProcessingStatus.Ready : ProcessingStatus.Pending,
            AiProcessingStatus = ProcessingStatus.Ready,
            AiSuggestedTitle = productTitle,
            AiSuggestedDescription = description,
            AiSuggestionSource = "csv-studio",
            AiSuggestedAt = now,
            ContentReviewedAt = null,
            CreatedAt = now,
            UpdatedAt = now,
        };

        source.ProductId = product.Id;
        for (var i = 0; i < imageEntries.Count; i++)
        {
            var entry = imageEntries[i];
            product.Images.Add(new ProductImage
            {
                Id = Guid.NewGuid(),
                ProductId = product.Id,
                Url = entry.Url,
                OriginalUrl = entry.OriginalUrl,
                Processing = entry.Processing,
                SortOrder = i,
            });
        }

        var aspectSort = 0;
        foreach (var pair in aspects)
        {
            product.Aspects.Add(new ProductAspect
            {
                Id = Guid.NewGuid(),
                ProductId = product.Id,
                Name = pair.Key,
                Value = pair.Value,
                Source = "crawl",
                SortOrder = aspectSort++,
            });
        }

        _db.SourceProducts.Add(source);
        _db.Products.Add(product);
        var initialVariants = ExtractProductVariants(
            studioProduct, product.Id, sku, canonicalSource, currency, costPrice, salePrice, pricing, resolveDns, now);
        if (initialVariants.Count > 0)
        {
            _db.ProductVariants.AddRange(initialVariants);
        }
        await _db.SaveChangesAsync(cancellationToken);

        if (!allImagesHosted)
        {
            TryEnqueueImageEnrichment(product.Id);
        }

        return new CsvStudioSyncItem(csvStudioId, source.Id, product.Id, product.Sku, product.Title, Created: true);
    }

    private async Task<List<JsonDocument>> FetchStudioProductsByIdsAsync(User actor, Guid teamId, IReadOnlyList<string> ids, CancellationToken cancellationToken)
    {
        var results = new List<JsonDocument>();
        var client = _httpFactory.CreateClient(CsvStudioOptions.HttpClientName);
        var baseUrl = (_options.BaseUrl ?? "http://127.0.0.1:8790").TrimEnd('/');

        foreach (var id in ids.Take(50))
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, new Uri($"{baseUrl}/api/products/{Uri.EscapeDataString(id)}", UriKind.Absolute));
            req.Headers.TryAddWithoutValidation(CsvStudioOptions.InternalSecretHeader, _options.InternalSecret);
            req.Headers.TryAddWithoutValidation(CsvStudioOptions.RoleHeader, "admin");
            req.Headers.TryAddWithoutValidation(CsvStudioOptions.OwnerHeader, actor.Id.ToString());
            req.Headers.TryAddWithoutValidation(CsvStudioOptions.TeamHeader, teamId.ToString());
            req.Headers.TryAddWithoutValidation(CsvStudioOptions.ScopeHeader, actor.Role == UserRole.SystemAdmin ? "all" : actor.Role == UserRole.TeamAdmin ? "team" : "own");
            try
            {
                using var res = await client.SendAsync(req, HttpCompletionOption.ResponseContentRead, cancellationToken);
                if (!res.IsSuccessStatusCode) continue;
                var json = await res.Content.ReadAsStringAsync(cancellationToken);
                using var wrapper = JsonDocument.Parse(json);
                if (wrapper.RootElement.TryGetProperty("product", out var prod) && prod.ValueKind == JsonValueKind.Object)
                {
                    results.Add(JsonDocument.Parse(prod.GetRawText()));
                }
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Could not fetch full CSV Studio product {Id} for Dropship sync", id);
            }
        }

        return results;
    }

    private async Task<Guid> ResolveTeamIdAsync(User actor, Guid? requestedTeamId, CancellationToken cancellationToken)
    {
        if (requestedTeamId is Guid explicitTeam)
        {
            if (!AccessRules.CanAccessTeam(actor, explicitTeam))
            {
                throw new AppException(403, "Không có quyền đồng bộ vào team này.", "forbidden");
            }

            return explicitTeam;
        }

        if (actor.TeamId is Guid ownTeam)
        {
            return ownTeam;
        }

        if (actor.Role == UserRole.SystemAdmin)
        {
            var firstTeam = await _db.Teams
                .AsNoTracking()
                .Where(t => t.IsActive)
                .OrderBy(t => t.CreatedAt)
                .Select(t => (Guid?)t.Id)
                .FirstOrDefaultAsync(cancellationToken);
            if (firstTeam is Guid id)
            {
                return id;
            }
        }

        throw new AppException(400, "Tài khoản chưa thuộc team nào để đồng bộ sản phẩm.", "team_required");
    }

    private async Task<decimal> ComputeSalePriceAsync(
        Guid teamId,
        string canonicalSource,
        string currency,
        decimal? costPrice,
        CancellationToken cancellationToken)
    {
        if (costPrice is null || costPrice.Value <= 0m) return 0m;
        if (currency != "USD") return costPrice.Value;

        var pricing = await _db.TeamPricingSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.TeamId == teamId, cancellationToken);
        return pricing is not null ? pricing.CalculateSalePrice(costPrice.Value, canonicalSource) : costPrice.Value;
    }

    private static int ComputeQuantity(JsonElement studioProduct)
    {
        var variantCount = ReadInt(studioProduct, "variant_count");
        var inStockCount = ReadInt(studioProduct, "in_stock_count");
        if (variantCount > 0 && inStockCount == 0) return 0;
        if (inStockCount > 0) return inStockCount.Value;
        return 1;
    }

    private static Dictionary<string, string> ExtractAspects(JsonElement studioProduct)
    {
        var aspects = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        void TryAdd(string? key, string? value)
        {
            var name = (key ?? string.Empty).Trim();
            var val = (value ?? string.Empty).Trim();
            if (name.Length == 0 || val.Length == 0) return;
            if (name.Length > 100) name = name[..100];
            if (val.Length > 400) val = val[..400];
            if (aspects.Count < 100 && !aspects.ContainsKey(name))
            {
                aspects[name] = val;
            }
        }

        TryAdd("Brand", ReadString(studioProduct, "brand"));
        TryAdd("UPC", ReadString(studioProduct, "upc"));

        if (studioProduct.TryGetProperty("specs", out var specs) && specs.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in specs.EnumerateObject())
            {
                if (prop.Value.ValueKind == JsonValueKind.String)
                {
                    TryAdd(prop.Name, prop.Value.GetString());
                }
            }
        }

        if (studioProduct.TryGetProperty("attributes", out var attrs) && attrs.ValueKind == JsonValueKind.Object)
        {
            TryAdd("Material", ReadString(attrs, "material"));
            TryAdd("Dimensions", ReadString(attrs, "dimensions"));
            TryAdd("Care instructions", ReadString(attrs, "care"));
            TryAdd("Country/Region of Manufacture", ReadString(attrs, "country_of_origin"));
            TryAdd("Fit", ReadString(attrs, "fit"));
        }

        return aspects;
    }

    private static string? ReadVerifiedCategoryId(JsonElement? edits)
    {
        var raw = ReadString(edits, "ebayCategoryId")?.Trim();
        if (string.IsNullOrWhiteSpace(raw) || raw.Length > 40 || !raw.All(char.IsAsciiDigit))
        {
            return null;
        }

        return raw;
    }

    private static string BuildRawMetadataJson(JsonElement studioProduct, JsonElement? edits, string csvStudioId, string? sourceSite)
    {
        var meta = new Dictionary<string, object?>
        {
            ["csvStudioId"] = string.IsNullOrWhiteSpace(csvStudioId) ? null : csvStudioId,
            ["sourceSite"] = sourceSite,
            ["brand"] = ReadString(studioProduct, "brand"),
            ["categoryName"] = ReadString(edits, "ebayCategoryName"),
            ["categoryPath"] = ReadString(edits, "ebayCategoryPath"),
            ["ebayItemId"] = ReadString(studioProduct, "ebayItemId"),
            ["ebayItemUrl"] = ReadString(studioProduct, "ebayItemUrl"),
            ["ebayItemTitle"] = ReadString(studioProduct, "ebayItemTitle"),
            ["ebaySold"] = ReadInt(studioProduct, "ebaySold"),
            ["ebayWatchers"] = ReadInt(studioProduct, "ebayWatchers"),
            ["inStockCount"] = ReadInt(studioProduct, "in_stock_count"),
            ["variantCount"] = ReadInt(studioProduct, "variant_count"),
        };
        return JsonSerializer.Serialize(meta);
    }

    private List<string> ConfiguredHostedBases()
    {
        var bases = new List<string>();
        foreach (var key in new[] { "CLOUDFLARE_R2_PUBLIC_URL", "CLOUDFLARE_IMAGES_DELIVERY_BASE" })
        {
            var val = (_configuration[key] ?? string.Empty).Trim().TrimEnd('/');
            if (val.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                bases.Add(val);
            }
        }

        return bases;
    }

    private static bool IsHostedCloudflareUrl(string url, IReadOnlyList<string> configuredBases)
    {
        foreach (var b in configuredBases)
        {
            if (url.StartsWith(b + "/", StringComparison.OrdinalIgnoreCase)
                || url.Equals(b, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            var host = uri.Host.ToLowerInvariant();
            if (host.EndsWith(".r2.dev", StringComparison.Ordinal) || host == "imagedelivery.net")
            {
                return true;
            }
        }

        return false;
    }

    private void TryEnqueueImageEnrichment(Guid productId)
    {
        try
        {
            _jobs.Enqueue<ProductEnrichmentJob>(job => job.Execute(productId));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not enqueue image enrichment for synced product {ProductId}", productId);
        }
    }

    private async Task<string> UniqueSkuAsync(Guid teamId, string source, string sourceProductId, CancellationToken cancellationToken)
    {
        var prefix = source.ToUpperInvariant() switch
        {
            "ALIEXPRESS" => "ALI",
            "AMAZON" => "AMZ",
            "WALMART" => "WMT",
            "ZORO" => "ZRO",
            "STAPLES" => "STP",
            "ETSY" => "ETS",
            "EBAY" => "EBY",
            "WEBSITE" => "WEB",
            _ => source[..Math.Min(3, source.Length)].ToUpperInvariant(),
        };

        var slug = new string(sourceProductId.Where(char.IsLetterOrDigit).Take(12).ToArray());
        var candidate = slug.Length >= 2 ? $"{prefix}-{slug}" : $"SKU-{Guid.NewGuid().ToString("N")[..8]}";
        var sku = candidate.ToUpperInvariant();
        var i = 1;
        // IgnoreQueryFilters: chỉ mục unique (TeamId, Sku) áp cho toàn team, tránh trùng SKU giữa hai nhân viên.
        while (await _db.Products.IgnoreQueryFilters().AnyAsync(p => p.TeamId == teamId && p.Sku == sku, cancellationToken))
        {
            sku = $"{candidate}-{i++}".ToUpperInvariant();
        }

        return sku;
    }

    private static string DeriveSourceProductId(string sourceUrl)
    {
        if (Uri.TryCreate(sourceUrl, UriKind.Absolute, out var uri))
        {
            var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length > 0)
            {
                return segments[^1];
            }
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sourceUrl)))[..12].ToLowerInvariant();
    }

    private static string Fingerprint(string source, string sourceProductId, string sourceUrl)
    {
        var normalized = $"{source.Trim().ToUpperInvariant()}|{sourceProductId.Trim().ToUpperInvariant()}|{sourceUrl.Trim().Split('#')[0]}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized))).ToLowerInvariant();
    }

    private static string? ReadString(JsonElement? el, string property)
    {
        if (el is null || el.Value.ValueKind != JsonValueKind.Object) return null;
        if (!el.Value.TryGetProperty(property, out var prop)) return null;
        return prop.ValueKind == JsonValueKind.String ? prop.GetString() : null;
    }

    private static decimal? ReadPositiveDecimal(JsonElement el, string property)
    {
        if (!el.TryGetProperty(property, out var prop)) return null;
        decimal val;
        if (prop.ValueKind == JsonValueKind.Number && prop.TryGetDecimal(out val))
        {
            return val > 0m ? val : null;
        }

        if (prop.ValueKind == JsonValueKind.String && decimal.TryParse(prop.GetString(), System.Globalization.CultureInfo.InvariantCulture, out val))
        {
            return val > 0m ? val : null;
        }

        return null;
    }

    private static int? ReadInt(JsonElement el, string property)
    {
        if (!el.TryGetProperty(property, out var prop)) return null;
        return prop.ValueKind == JsonValueKind.Number && prop.TryGetInt32(out var v) ? v : null;
    }

    private static List<string> ReadStringList(JsonElement el, string property)
    {
        var list = new List<string>();
        if (!el.TryGetProperty(property, out var prop) || prop.ValueKind != JsonValueKind.Array) return list;
        foreach (var item in prop.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                var s = item.GetString()?.Trim();
                if (!string.IsNullOrEmpty(s)) list.Add(s);
            }
        }

        return list;
    }

    private static List<ProductVariant> ExtractProductVariants(
        JsonElement studioProduct,
        Guid productId,
        string baseSku,
        string canonicalSource,
        string currency,
        decimal? defaultCost,
        decimal defaultSalePrice,
        TeamPricingSetting? pricing,
        bool resolveDns,
        DateTimeOffset now)
    {
        var result = new List<ProductVariant>();
        if (!studioProduct.TryGetProperty("variants", out var variantsEl) || variantsEl.ValueKind != JsonValueKind.Array)
        {
            return result;
        }

        var rawItems = variantsEl.EnumerateArray().Where(el => el.ValueKind == JsonValueKind.Object).Take(200).ToList();
        if (rawItems.Count == 0) return result;

        var parsed = new List<(string Size, string Color, string? RawSku, decimal? Cost, decimal? CompareAt, int Qty, string? ImageUrl)>();
        var seenPairs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in rawItems)
        {
            var size = ReadVariantOption(item, "size", ["Size", "Shoe Size", "Clothing Size"]);
            var color = ReadVariantOption(item, "color", ["Color", "Colour", "Style", "Pattern"]);
            if (size.Length == 0 && color.Length == 0) continue;
            if (size.Length > 40) size = size[..40].Trim();
            if (color.Length > 40) color = color[..40].Trim();

            var pairKey = $"{color}|{size}";
            if (!seenPairs.Add(pairKey)) continue;

            var rawSku = ReadString(item, "sku")?.Trim();
            var cost = ReadPositiveDecimal(item, "price") ?? defaultCost;
            var compareAt = ReadPositiveDecimal(item, "compare_at_price") ?? ReadPositiveDecimal(item, "compareAt");
            var inStock = item.TryGetProperty("in_stock", out var st) && st.ValueKind == JsonValueKind.False
                ? false
                : true;
            var stockQty = ReadInt(item, "stock_qty");
            var qty = !inStock ? 0 : (stockQty is > 0 ? stockQty.Value : 1);

            string? imgUrl = null;
            var rawImg = ReadString(item, "image")?.Trim();
            if (!string.IsNullOrWhiteSpace(rawImg) && rawImg.Length <= 2000)
            {
                var safe = UrlSafety.SanitizeImageUrls([rawImg], resolveDns, out _);
                if (safe.Count > 0 && safe[0].Length <= 2000) imgUrl = safe[0];
            }

            parsed.Add((size, color, rawSku, cost, compareAt, qty, imgUrl));
        }

        // Chỉ tạo ma trận ProductVariants khi sản phẩm thực sự có từ 2 biến thể khác nhau trở lên (hoặc có tùy chọn màu/size rõ ràng).
        if (parsed.Count < 2) return result;

        var seenSkus = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var prefix = canonicalSource.ToUpperInvariant() switch
        {
            "AMAZON" => "AMZ",
            "WALMART" => "WMT",
            "ALIEXPRESS" => "ALI",
            _ => baseSku.Length >= 3 ? baseSku[..Math.Min(8, baseSku.Length)] : "VAR",
        };

        for (var i = 0; i < parsed.Count; i++)
        {
            var v = parsed[i];
            var sale = v.Cost is > 0m
                ? (currency == "USD" && pricing is not null ? pricing.CalculateSalePrice(v.Cost.Value, canonicalSource) : v.Cost.Value)
                : (defaultSalePrice > 0m ? defaultSalePrice : 1m);
            if (sale <= 0m) sale = 1m;

            string candidateSku;
            if (!string.IsNullOrWhiteSpace(v.RawSku))
            {
                var cleaned = new string(v.RawSku.Where(c => char.IsLetterOrDigit(c) || c == '-').ToArray()).ToUpperInvariant();
                candidateSku = cleaned.Length >= 3
                    ? (cleaned.StartsWith(prefix + "-", StringComparison.OrdinalIgnoreCase) ? cleaned : $"{prefix}-{cleaned}")
                    : $"{baseSku}-V{i + 1}";
            }
            else
            {
                var slug = new string($"{v.Color}-{v.Size}".Where(c => char.IsLetterOrDigit(c) || c == '-').ToArray()).Trim('-').ToUpperInvariant();
                candidateSku = slug.Length > 0 ? $"{baseSku}-{slug}" : $"{baseSku}-V{i + 1}";
            }

            if (candidateSku.Length > 45) candidateSku = candidateSku[..45].TrimEnd('-');
            if (candidateSku.Length < 3) candidateSku = $"VAR-{i + 1:D3}";
            var finalSku = candidateSku;
            var suffix = 1;
            while (!seenSkus.Add(finalSku))
            {
                finalSku = $"{candidateSku[..Math.Min(40, candidateSku.Length)]}-{suffix++}";
            }

            result.Add(new ProductVariant
            {
                Id = Guid.NewGuid(),
                ProductId = productId,
                Size = v.Size,
                Color = v.Color,
                Sku = finalSku,
                SalePrice = Math.Round(sale, 2),
                ListPrice = v.CompareAt is > 0m && v.CompareAt > sale ? Math.Round(v.CompareAt.Value, 2) : null,
                CostPrice = v.Cost is > 0m ? Math.Round(v.Cost.Value, 2) : null,
                Quantity = v.Qty,
                ImageUrl = v.ImageUrl,
                SortOrder = i,
                UpdatedAt = now,
            });
        }

        return result;
    }

    private static string ReadVariantOption(JsonElement variant, string directProperty, string[] optionKeys)
    {
        var direct = ReadString(variant, directProperty)?.Trim();
        if (!string.IsNullOrWhiteSpace(direct)) return direct;
        if (variant.TryGetProperty("options", out var opts) && opts.ValueKind == JsonValueKind.Object)
        {
            foreach (var key in optionKeys)
            {
                foreach (var prop in opts.EnumerateObject())
                {
                    if (string.Equals(prop.Name.Trim(), key, StringComparison.OrdinalIgnoreCase) && prop.Value.ValueKind == JsonValueKind.String)
                    {
                        var val = prop.Value.GetString()?.Trim();
                        if (!string.IsNullOrWhiteSpace(val)) return val;
                    }
                }
            }
        }
        return string.Empty;
    }
}

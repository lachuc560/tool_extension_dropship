using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Common.Catalog;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Common.Http;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Products;
using Hangfire;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.SourceProducts;

public class SourceProductService
{
    private readonly AppDbContext _db;
    private readonly IHostEnvironment _environment;
    private readonly IBackgroundJobClient _jobs;
    private readonly ILogger<SourceProductService> _logger;
    private readonly Trending.TrendingImportLinker _trending;

    public SourceProductService(
        AppDbContext db,
        IHostEnvironment environment,
        IBackgroundJobClient jobs,
        ILogger<SourceProductService> logger,
        Trending.TrendingImportLinker trending)
    {
        _db = db;
        _environment = environment;
        _jobs = jobs;
        _logger = logger;
        _trending = trending;
    }

    public async Task<ImportSourceProductResponse> ImportAsync(
        User actor,
        Guid teamId,
        ImportSourceProductRequest request,
        CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        if (!AccessRules.CanAccessTeam(actor, teamId))
        {
            throw new AppException(403, "Không có quyền import vào team này.", "forbidden");
        }

        var errors = new Dictionary<string, string[]>();

        CatalogChannel channel;
        PodKind podKind;
        var channelValid = true;
        try
        {
            channel = CatalogRules.ParseChannel(request.Channel);
            podKind = CatalogRules.ParsePodKind(channel, request.PodKind);
        }
        catch (AppException ex)
        {
            if (ex.FieldErrors is not null)
            {
                foreach (var pair in ex.FieldErrors)
                {
                    errors[pair.Key] = pair.Value;
                }
            }
            else
            {
                errors["channel"] = [ex.Message];
            }

            channel = CatalogChannel.Dropship;
            podKind = PodKind.None;
            channelValid = false;
        }

        var canonicalSource = string.Empty;
        if (channelValid && !SourceCatalog.TryCanonicalize(channel, request.Source, out canonicalSource))
        {
            var channelLabel = channel == CatalogChannel.Pod ? "POD" : "Dropship";
            errors["source"] = [$"{channelLabel} chỉ hỗ trợ nguồn: {SourceCatalog.AllowedLabel(channel)}."];
        }

        var sourceProductId = (request.SourceProductId ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(sourceProductId))
        {
            errors["sourceProductId"] = ["Thiếu mã sản phẩm nguồn."];
        }
        else if (sourceProductId.Length > 120)
        {
            errors["sourceProductId"] = ["Mã sản phẩm nguồn tối đa 120 ký tự."];
        }

        var title = (request.Title ?? string.Empty).Trim();
        if (title.Length < 3)
        {
            errors["title"] = ["Title quá ngắn."];
        }
        else if (title.Length > 500)
        {
            errors["title"] = ["Title tối đa 500 ký tự."];
        }

        var description = request.Description?.Trim();
        if (description is { Length: > 50_000 })
        {
            errors["description"] = ["Mô tả tối đa 50.000 ký tự."];
        }

        if ((request.SourceUrl ?? string.Empty).Trim().Length > 2000)
        {
            errors["sourceUrl"] = ["URL nguồn tối đa 2000 ký tự."];
        }

        var currency = (request.Currency ?? "USD").Trim().ToUpperInvariant();
        if (currency.Length != 3)
        {
            errors["currency"] = ["Currency phải gồm 3 ký tự."];
        }

        if (request.Price <= 0)
        {
            errors["price"] = ["Giá phải lớn hơn 0."];
        }

        var resolveDns = !_environment.IsEnvironment("Testing");
        if (!UrlSafety.TryValidatePublicHttps(request.SourceUrl, resolveDns, out _, out var urlError))
        {
            errors["sourceUrl"] = [urlError];
        }

        var images = UrlSafety.SanitizeImageUrls(request.Images, resolveDns, out var warnings);
        var tooLong = images.Count(url => url.Length > 2000);
        if (tooLong > 0)
        {
            images = images.Where(url => url.Length <= 2000).ToList();
            warnings.Add($"Bỏ qua {tooLong} ảnh có URL dài hơn 2000 ký tự.");
        }

        if (images.Count == 0)
        {
            errors["images"] = ["Cần ít nhất một ảnh HTTPS hợp lệ."];
        }

        var itemSpecifics = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in request.ItemSpecifics ?? new Dictionary<string, string>())
        {
            var name = pair.Key?.Trim() ?? string.Empty;
            var value = pair.Value?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(value)) continue;
            if (name.Length > 100 || value.Length > 400)
            {
                errors["itemSpecifics"] = ["Tên thuộc tính tối đa 100 ký tự, giá trị tối đa 400 ký tự."];
                break;
            }

            itemSpecifics[name] = value;
            if (itemSpecifics.Count >= 100) break;
        }

        if (errors.Count > 0)
        {
            throw new AppException(400, "Dữ liệu import không hợp lệ.", "validation_error", errors);
        }

        var salePrice = request.Price;
        if (currency == "USD")
        {
            var pricing = await _db.TeamPricingSettings.AsNoTracking().FirstOrDefaultAsync(x => x.TeamId == teamId, cancellationToken);
            if (pricing is not null) salePrice = pricing.CalculateSalePrice(request.Price, canonicalSource);
        }
        else
        {
            // Không có tỷ giá được duyệt nên giữ nguyên đơn vị và giá nguồn, chỉ nhắc người dùng đặt giá USD khi listing.
            warnings.Add($"Giá nguồn là {currency}, cần đặt giá bán USD trước khi listing");
        }

        var rawJson = SerializeOptional(request.Raw);
        var variantsJson = SerializeOptional(request.Variants);
        var imagesJson = JsonSerializer.Serialize(images);
        var now = DateTimeOffset.UtcNow;
        var source = new SourceProduct
        {
            Id = Guid.NewGuid(),
            TeamId = teamId,
            ImportedByUserId = actor.Id,
            Channel = channel,
            PodKind = podKind,
            Source = canonicalSource,
            SourceProductId = sourceProductId,
            SourceUrl = (request.SourceUrl ?? string.Empty).Trim(),
            Title = title,
            Description = description,
            Price = request.Price,
            Currency = currency,
            ImagesJson = imagesJson,
            VariantsJson = variantsJson,
            ItemSpecificsJson = JsonSerializer.Serialize(itemSpecifics),
            RawJson = rawJson,
            Fingerprint = Fingerprint(canonicalSource, sourceProductId, request.SourceUrl ?? string.Empty),
            CreatedAt = now,
            UpdatedAt = now
        };
        var autoTags = ProductAutoTagger.Build(
            categoryName: ProductAutoTagger.ExtractStringFromRaw(request.Raw, "ebayCategoryName", "categoryName", "category"),
            categoryPath: ProductAutoTagger.ExtractStringFromRaw(request.Raw, "ebayCategoryPath", "categoryPath"),
            breadcrumb: ProductAutoTagger.ExtractBreadcrumbFromRaw(request.Raw),
            brand: ProductAutoTagger.ExtractStringFromRaw(request.Raw, "brand"),
            aspects: itemSpecifics,
            currency: currency);
        var product = new Product
        {
            Id = Guid.NewGuid(),
            TeamId = teamId,
            SourceProductId = source.Id,
            AssigneeUserId = source.ImportedByUserId,
            TagsJson = JsonSerializer.Serialize(autoTags),
            Channel = channel,
            PodKind = podKind,
            Sku = await UniqueSkuAsync(teamId, canonicalSource, sourceProductId, cancellationToken),
            Title = title.Length > 80 ? title[..80].Trim() : title,
            Description = description,
            CostPrice = request.Price,
            SalePrice = salePrice,
            Currency = currency,
            Quantity = 1,
            Status = ProductStatus.Draft,
            HasUserEdits = false,
            ImageProcessingStatus = ProcessingStatus.Pending,
            AiProcessingStatus = ProcessingStatus.Pending,
            CreatedAt = now,
            UpdatedAt = now
        };
        source.ProductId = product.Id;
        foreach (var (url, index) in images.Select((url, index) => (url, index)))
        {
            product.Images.Add(new ProductImage
            {
                Id = Guid.NewGuid(),
                ProductId = product.Id,
                Url = url,
                OriginalUrl = url,
                Processing = "Pending",
                SortOrder = index
            });
        }
        foreach (var (pair, index) in itemSpecifics.Select((pair, index) => (pair, index)))
        {
            product.Aspects.Add(new ProductAspect
            {
                Id = Guid.NewGuid(),
                ProductId = product.Id,
                Name = pair.Key,
                Value = pair.Value,
                // Giữ dấu vết nguồn để lưu tay sau này không biến dữ liệu crawl thành AI.
                Source = "crawl",
                SortOrder = index
            });
        }

        var transaction = _db.Database.IsRelational()
            ? await _db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        try
        {
            _db.SourceProducts.Add(source);
            _db.Products.Add(product);
            await _db.SaveChangesAsync(cancellationToken);
            if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex)
        {
            // Hai nhân viên nhập cùng sản phẩm cùng lúc: SKU vừa được người kia lấy (unique TeamId+Sku).
            if (transaction is not null) await transaction.RollbackAsync(cancellationToken);
            _logger.LogWarning(ex, "Import conflict (likely duplicate SKU) for team {TeamId}", teamId);
            throw new AppException(409, "Sản phẩm này vừa được người khác nhập cùng lúc. Bấm nhập lại để tạo bản ghi mới.", "import_conflict");
        }
        catch (Exception ex)
        {
            if (transaction is not null) await transaction.RollbackAsync(cancellationToken);
            _logger.LogError(ex, "Could not create product from extension import for team {TeamId}", teamId);
            throw new AppException(500, "Không nhập được sản phẩm vào kho. Thử lại.", "import_failed");
        }
        finally
        {
            if (transaction is not null) await transaction.DisposeAsync();
        }

        // Nhập từ trang "Sản phẩm trending" (cùng ASIN / mã nguồn) → dòng trending sang "Đã nhập". Lỗi không làm hỏng lần nhập.
        await _trending.LinkAsync(source, cancellationToken);

        try
        {
            _jobs.Enqueue<ProductEnrichmentJob>(job => job.Execute(product.Id));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not enqueue enrichment for product {ProductId}", product.Id);
            warnings.Add("Sản phẩm đã vào kho nhưng chưa xếp được hàng xử lý. Mở sản phẩm và bấm Thử lại.");
        }

        return new ImportSourceProductResponse
        {
            Result = "created",
            SourceProductId = source.Id,
            ProductId = product.Id,
            Title = source.Title,
            Channel = source.Channel.ToString(),
            Warnings = warnings,
            EnrichmentStatus = "Processing"
        };
    }

    public async Task<PagedResult<SourceProductDto>> ListAsync(
        User actor, string? source, string? channel, CancellationToken cancellationToken,
        int? page = null, int pageSize = 50, string? sort = null, string? dir = null, string? search = null)
    {
        var query = Visible(actor);
        if (!string.IsNullOrWhiteSpace(source)) query = query.Where(s => s.Source == source);
        if (!string.IsNullOrWhiteSpace(channel))
        {
            var parsed = CatalogRules.ParseChannel(channel);
            query = query.Where(s => s.Channel == parsed);
        }
        var term = search?.Trim() ?? string.Empty;
        if (term.Length > 0)
        {
            if (_db.Database.IsRelational())
            {
                var pattern = "%" + term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
                query = query.Where(s => EF.Functions.ILike(s.Title, pattern) || EF.Functions.ILike(s.SourceProductId, pattern));
            }
            else query = query.Where(s => s.Title.Contains(term, StringComparison.OrdinalIgnoreCase) || s.SourceProductId.Contains(term, StringComparison.OrdinalIgnoreCase));
        }
        var currentPage = Math.Max(1, page ?? 1);
        var size = page.HasValue ? Math.Clamp(pageSize, 10, 200) : 200;
        var ascending = string.Equals(dir, "asc", StringComparison.OrdinalIgnoreCase);
        var ordered = (sort, ascending) switch
        {
            ("createdAt", true) => query.OrderBy(s => s.CreatedAt),
            ("createdAt", false) => query.OrderByDescending(s => s.CreatedAt),
            ("title", true) => query.OrderBy(s => s.Title),
            ("title", false) => query.OrderByDescending(s => s.Title),
            ("sku", true) => query.OrderBy(s => s.SourceProductId),
            ("sku", false) => query.OrderByDescending(s => s.SourceProductId),
            ("salePrice", true) => query.OrderBy(s => s.Price),
            ("salePrice", false) => query.OrderByDescending(s => s.Price),
            (_, true) => query.OrderBy(s => s.UpdatedAt),
            _ => query.OrderByDescending(s => s.UpdatedAt)
        };
        var total = page.HasValue ? await query.CountAsync(cancellationToken) : 0;
        var offset = (int)Math.Min((long)(currentPage - 1) * size, int.MaxValue);
        var rows = await ordered.ThenBy(s => s.Id).AsNoTracking().Skip(offset).Take(size).ToListAsync(cancellationToken);
        await HideInaccessibleProductLinksAsync(actor, rows, cancellationToken);
        var names = await ImporterNamesAsync(rows.Select(row => row.ImportedByUserId), cancellationToken);
        return new(rows.Select(row => ToDto(row, includePayload: false, names.GetValueOrDefault(row.ImportedByUserId))).ToList(),
            page.HasValue ? total : rows.Count, currentPage, size);
    }

    public async Task<SourceProductDto> GetAsync(User actor, Guid id, CancellationToken cancellationToken)
    {
        var row = await Visible(actor).AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
        if (row is null)
        {
            throw new AppException(404, "Không tìm thấy source product.", "not_found");
        }

        await HideInaccessibleProductLinksAsync(actor, [row], cancellationToken);
        var names = await ImporterNamesAsync([row.ImportedByUserId], cancellationToken);
        return ToDto(row, includePayload: true, names.GetValueOrDefault(row.ImportedByUserId));
    }

    // Nhiều nhân viên crawl chung một kho: tên người nhập giúp lọc hàng theo seller mà không lộ user team khác
    // (snapshot đã được giới hạn theo team trước khi tra tên).
    private async Task<Dictionary<Guid, string>> ImporterNamesAsync(IEnumerable<Guid> userIds, CancellationToken cancellationToken)
    {
        var ids = userIds.Distinct().ToList();
        if (ids.Count == 0) return [];
        return await _db.Users.AsNoTracking().Where(u => ids.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);
    }

    // An administrator can transfer the product while its source still belongs to the importer.
    // Only untracked response snapshots are passed here.
    private async Task HideInaccessibleProductLinksAsync(User actor, IReadOnlyList<SourceProduct> rows, CancellationToken ct)
    {
        if (actor.Role != UserRole.Employee) return;
        var ids = rows.Where(s => s.ProductId.HasValue).Select(s => s.ProductId!.Value).Distinct().ToList();
        if (ids.Count == 0) return;
        var visible = await _db.Products.Where(p => ids.Contains(p.Id)).Select(p => p.Id).ToHashSetAsync(ct);
        foreach (var row in rows)
            if (row.ProductId is Guid id && !visible.Contains(id)) row.ProductId = null;
    }

    public async Task<Guid> ConvertAsync(User actor, Guid id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var source = await Visible(actor).FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
        if (source is null)
        {
            throw new AppException(404, "Không tìm thấy source product.", "not_found");
        }

        if (source.ProductId is Guid existingProductId)
        {
            if (actor.Role == UserRole.Employee && !await _db.Products.AnyAsync(p => p.Id == existingProductId, cancellationToken))
                throw new AppException(409, "Sản phẩm nguồn đã được chuyển đổi.", "source_already_converted");
            return existingProductId;
        }

        var already = await _db.Products.AsNoTracking().FirstOrDefaultAsync(p => p.SourceProductId == source.Id, cancellationToken);
        if (already is not null)
        {
            source.ProductId = already.Id;
            await _db.SaveChangesAsync(cancellationToken);
            return already.Id;
        }

        var images = JsonSerializer.Deserialize<List<string>>(source.ImagesJson) ?? [];
        var sku = await UniqueSkuAsync(source.TeamId, source.Source, source.SourceProductId, cancellationToken);
        var product = new Product
        {
            Id = Guid.NewGuid(),
            TeamId = source.TeamId,
            SourceProductId = source.Id,
            AssigneeUserId = source.ImportedByUserId,
            Channel = source.Channel,
            PodKind = source.PodKind,
            Sku = sku,
            Title = source.Title.Length > 80 ? source.Title[..80] : source.Title,
            Description = source.Description,
            CostPrice = source.Price,
            SalePrice = source.Price,
            Currency = source.Currency,
            Quantity = 1,
            Status = ProductStatus.Draft,
            HasUserEdits = false,
            ImageProcessingStatus = ProcessingStatus.Pending,
            AiProcessingStatus = ProcessingStatus.Pending
        };
        foreach (var (url, index) in images.Select((url, index) => (url, index)))
        {
            product.Images.Add(new ProductImage
            {
                Id = Guid.NewGuid(),
                ProductId = product.Id,
                Url = url,
                OriginalUrl = url,
                Processing = "Pending",
                SortOrder = index
            });
        }
        foreach (var (pair, index) in ParseDictionary(source.ItemSpecificsJson).Select((pair, index) => (pair, index)))
        {
            product.Aspects.Add(new ProductAspect
            {
                Id = Guid.NewGuid(),
                ProductId = product.Id,
                Name = pair.Key,
                Value = pair.Value,
                Source = "crawl",
                SortOrder = index
            });
        }
        _db.Products.Add(product);
        source.ProductId = product.Id;
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception)
        {
            throw new AppException(500, "Không chuyển được source product. Thử lại.", "convert_failed");
        }
        _jobs.Enqueue<ProductEnrichmentJob>(job => job.Execute(product.Id));
        return product.Id;
    }

    private IQueryable<SourceProduct> Visible(User actor)
    {
        var query = _db.SourceProducts.AsQueryable();
        if (actor.Role == UserRole.SystemAdmin)
        {
            return query;
        }

        return actor.TeamId is null ? query.Where(_ => false) : query.Where(s => s.TeamId == actor.TeamId);
    }

    private static string SourcePrefix(string source) => source.ToUpperInvariant() switch
    {
        "ALIEXPRESS" => "ALI",
        "AMAZON" => "AMZ",
        "WALMART" => "WMT",
        "ZORO" => "ZRO",
        "STAPLES" => "STP",
        "ETSY" => "ETS",
        "EBAY" => "EBY",
        "WEBSITE" => "WEB",
        _ => source[..Math.Min(3, source.Length)].ToUpperInvariant()
    };

    private async Task<string> UniqueSkuAsync(Guid teamId, string source, string sourceProductId, CancellationToken cancellationToken)
    {
        var prefix = $"{SourcePrefix(source)}-{new string(sourceProductId.Where(char.IsLetterOrDigit).Take(12).ToArray())}";
        if (prefix.Length < 3)
        {
            prefix = $"SKU-{Guid.NewGuid().ToString("N")[..8]}";
        }

        var sku = prefix.ToUpperInvariant();
        var i = 1;
        while (await _db.Products.IgnoreQueryFilters().AnyAsync(p => p.TeamId == teamId && p.Sku == sku, cancellationToken))
        {
            sku = $"{prefix}-{i++}".ToUpperInvariant();
        }

        return sku;
    }

    private static string? SerializeOptional(JsonElement? element)
    {
        if (element is null || element.Value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return null;
        }

        return element.Value.GetRawText();
    }

    private static string Fingerprint(string source, string sourceProductId, string sourceUrl)
    {
        var normalized = $"{source.Trim().ToUpperInvariant()}|{sourceProductId.Trim().ToUpperInvariant()}|{sourceUrl.Trim().Split('#')[0]}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized))).ToLowerInvariant();
    }

    private static SourceProductDto ToDto(SourceProduct row, bool includePayload, string? importedByName = null)
    {
        var images = JsonSerializer.Deserialize<List<string>>(row.ImagesJson) ?? [];
        return new SourceProductDto
        {
            Id = row.Id,
            Source = row.Source,
            Channel = row.Channel.ToString(),
            PodKind = row.PodKind.ToString(),
            SourceProductId = row.SourceProductId,
            SourceUrl = row.SourceUrl,
            Title = row.Title,
            Description = row.Description,
            Price = row.Price,
            Currency = row.Currency,
            Images = images,
            ImageCount = images.Count,
            HasVariants = !string.IsNullOrWhiteSpace(row.VariantsJson) && row.VariantsJson is not ("null" or "{}"),
            Variants = includePayload ? ParseJson(row.VariantsJson) : null,
            ItemSpecifics = ParseDictionary(row.ItemSpecificsJson),
            Raw = includePayload ? ParseJson(row.RawJson) : null,
            CreatedAt = row.CreatedAt,
            UpdatedAt = row.UpdatedAt,
            ProductId = row.ProductId,
            ImportedByUserId = row.ImportedByUserId,
            ImportedByName = importedByName,
            Fingerprint = row.Fingerprint
        };
    }

    private static Dictionary<string, string> ParseDictionary(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(json)
                ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
        catch (JsonException)
        {
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    private static JsonElement? ParseJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

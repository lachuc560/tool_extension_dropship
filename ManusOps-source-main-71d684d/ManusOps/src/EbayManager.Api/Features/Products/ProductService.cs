using System.Text.Json;
using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Common.Catalog;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Common.Http;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Products;

public class ProductService
{
    private readonly AppDbContext _db;
    private readonly IHostEnvironment _environment;

    public ProductService(AppDbContext db, IHostEnvironment environment)
    {
        _db = db;
        _environment = environment;
    }

    public async Task<PagedResult<ProductDto>> ListAsync(User actor, string? status, string? channel, CancellationToken cancellationToken,
        string[]? tags = null, string? assignee = null, string? search = null,
        int? page = null, int pageSize = 50, string? sort = null, string? dir = null)
    {
        var normalizedTags = NormalizeTags(tags ?? []);
        var term = search?.Trim() ?? string.Empty;
        IQueryable<Product> source = _db.Products;
        if (_db.Database.IsRelational() && (normalizedTags.Count > 0 || term.Length > 0))
        {
            var tagsJson = JsonSerializer.Serialize(normalizedTags);
            var pattern = "%" + term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            // So từng phần tử JSON để dấu phẩy, dấu ngoặc và ký tự LIKE trong tag không khớp nhầm.
            // Toàn bộ giá trị được truyền bằng tham số; lọc diễn ra trước giới hạn 200 sản phẩm.
            source = _db.Products.FromSqlInterpolated($"""
                SELECT p.* FROM "Products" AS p
                WHERE NOT EXISTS (
                    SELECT 1 FROM jsonb_array_elements_text({tagsJson}::jsonb) AS wanted(value)
                    WHERE NOT EXISTS (
                        SELECT 1 FROM jsonb_array_elements_text(p."TagsJson") AS tag(value)
                        WHERE lower(tag.value) = lower(wanted.value)))
                AND ({term} = '' OR p."Title" ILIKE {pattern} OR p."Sku" ILIKE {pattern}
                    OR EXISTS (SELECT 1 FROM jsonb_array_elements_text(p."TagsJson") AS tag(value)
                        WHERE tag.value ILIKE {pattern}))
                """);
        }
        IQueryable<Product> query = Visible(actor, source)
            .Include(p => p.AssigneeUser)
            .Include(p => p.SourceProduct)
            .Include(p => p.Images)
            .Include(p => p.Aspects);
        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<ProductStatus>(status, true, out var parsed))
        {
            query = query.Where(p => p.Status == parsed);
        }

        if (!string.IsNullOrWhiteSpace(channel))
        {
            var parsedChannel = CatalogRules.ParseChannel(channel);
            query = query.Where(p => p.Channel == parsedChannel);
        }

        if (!string.IsNullOrWhiteSpace(assignee))
        {
            if (assignee.Equals("none", StringComparison.OrdinalIgnoreCase))
                query = query.Where(p => p.AssigneeUser == null || (p.AssigneeUser.TeamId != p.TeamId
                    && !(p.AssigneeUser.TeamId == null && p.AssigneeUser.Role == UserRole.SystemAdmin)));
            else
            {
                var id = actor.Id;
                if (!assignee.Equals("me", StringComparison.OrdinalIgnoreCase) && !Guid.TryParse(assignee, out id))
                    throw new AppException(400, "Bộ lọc người phụ trách không hợp lệ.", "validation_error",
                        new Dictionary<string, string[]> { ["assignee"] = ["Chọn Tôi, Chưa giao hoặc một người phụ trách."] });
                query = query.Where(p => p.AssigneeUserId == id && p.AssigneeUser != null
                    && (p.AssigneeUser.TeamId == p.TeamId || (p.AssigneeUser.TeamId == null && p.AssigneeUser.Role == UserRole.SystemAdmin)));
            }
        }

        var currentPage = Math.Max(1, page ?? 1);
        var size = page.HasValue ? Math.Clamp(pageSize, 10, 200) : 200;
        var ascending = string.Equals(dir, "asc", StringComparison.OrdinalIgnoreCase);
        var ordered = (sort, ascending) switch
        {
            ("createdAt", true) => query.OrderBy(p => p.CreatedAt),
            ("createdAt", false) => query.OrderByDescending(p => p.CreatedAt),
            ("title", true) => query.OrderBy(p => p.Title),
            ("title", false) => query.OrderByDescending(p => p.Title),
            ("sku", true) => query.OrderBy(p => p.Sku),
            ("sku", false) => query.OrderByDescending(p => p.Sku),
            ("salePrice", true) => query.OrderBy(p => p.SalePrice),
            ("salePrice", false) => query.OrderByDescending(p => p.SalePrice),
            ("status", true) => query.OrderBy(p => p.Status),
            ("status", false) => query.OrderByDescending(p => p.Status),
            (_, true) => query.OrderBy(p => p.UpdatedAt),
            _ => query.OrderByDescending(p => p.UpdatedAt)
        };
        // Khoá phụ ổn định giúp các dòng cùng thời gian không nhảy giữa hai trang.
        var stable = ordered.ThenBy(p => p.Id).AsNoTracking();
        var offset = (int)Math.Min((long)(currentPage - 1) * size, int.MaxValue);
        if (!_db.Database.IsRelational())
        {
            var candidates = await stable.ToListAsync(cancellationToken);
            var filtered = candidates.Where(p => normalizedTags.All(tag => ParseStringList(p.TagsJson).Contains(tag, StringComparer.OrdinalIgnoreCase))
                && (term.Length == 0 || p.Title.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || p.Sku.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || ParseStringList(p.TagsJson).Any(tag => tag.Contains(term, StringComparison.OrdinalIgnoreCase)))).ToList();
            return new(filtered.Skip(offset).Take(size).Select(ToDto).ToList(), filtered.Count, currentPage, size);
        }
        var total = page.HasValue ? await query.CountAsync(cancellationToken) : 0;
        var rows = await stable.Skip(offset).Take(size).ToListAsync(cancellationToken);
        return new(rows.Select(ToDto).ToList(), page.HasValue ? total : rows.Count, currentPage, size);
    }

    public async Task<ProductDto> GetAsync(User actor, Guid id, CancellationToken cancellationToken)
    {
        var product = await Visible(actor)
            .Include(p => p.AssigneeUser)
            .Include(p => p.SourceProduct)
            .Include(p => p.Images)
            .Include(p => p.Aspects)
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (product is null)
        {
            throw new AppException(404, "Không tìm thấy sản phẩm.", "not_found");
        }

        return ToDto(product);
    }

    public async Task<ProductDto> SaveAsync(User actor, Guid id, SaveProductRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var product = await Visible(actor)
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (product is null)
        {
            throw new AppException(404, "Không tìm thấy sản phẩm.", "not_found");
        }

        var errors = new Dictionary<string, string[]>();
        var title = request.Title?.Trim() ?? string.Empty;
        if (title.Length < 3 || title.Length > 80)
        {
            errors["title"] = ["Title eBay nên từ 3 đến 80 ký tự."];
        }

        var sku = request.Sku?.Trim().ToUpperInvariant() ?? string.Empty;
        if (sku.Length < 3)
        {
            errors["sku"] = ["SKU phải từ 3 ký tự."];
        }

        if (request.SalePrice <= 0)
        {
            errors["salePrice"] = ["Giá bán phải lớn hơn 0."];
        }

        var currency = (request.Currency ?? "USD").Trim().ToUpperInvariant();
        if (currency.Length != 3)
        {
            errors["currency"] = ["Currency không hợp lệ."];
        }

        if (request.Quantity < 0)
        {
            errors["quantity"] = ["Quantity không được âm."];
        }

        if (!Enum.TryParse<ProductStatus>(request.Status, true, out var status))
        {
            errors["status"] = ["Status phải là Draft, Ready hoặc Archived."];
        }

        var resolveDns = !_environment.IsEnvironment("Testing");
        var images = UrlSafety.SanitizeImageUrls(request.ImageUrls, resolveDns, out _);
        if (images.Count == 0)
        {
            errors["imageUrls"] = ["Cần ít nhất một ảnh HTTPS hợp lệ."];
        }

        // The unique (TeamId, Sku) index applies across all sellers in the team.
        var skuTaken = await _db.Products.IgnoreQueryFilters().AnyAsync(p => p.TeamId == product.TeamId && p.Sku == sku && p.Id != product.Id, cancellationToken);
        if (skuTaken)
        {
            errors["sku"] = ["SKU đã tồn tại trong team."];
        }

        var description = request.Description?.Trim();
        if (description is { Length: > 50_000 })
        {
            errors["description"] = ["Mô tả quá dài (tối đa 50.000 ký tự)."];
        }

        foreach (var url in images)
        {
            if (url.Length > 2000)
            {
                errors["imageUrls"] = ["URL ảnh tối đa 2000 ký tự."];
                break;
            }
        }

        var categoryId = request.CategoryId?.Trim();
        if (categoryId is { Length: > 40 } || (categoryId is { Length: > 0 } && !categoryId.All(char.IsAsciiDigit)))
            errors["categoryId"] = ["Mã danh mục eBay chỉ chứa chữ số, tối đa 40 ký tự."];
        var marketplaceId = request.MarketplaceId?.Trim().ToUpperInvariant();
        if (marketplaceId is not null && (marketplaceId.Length > 20 || !marketplaceId.StartsWith("EBAY_", StringComparison.Ordinal)
            || !marketplaceId.All(c => char.IsAsciiLetterUpper(c) || c == '_')))
            errors["marketplaceId"] = ["Chọn marketplace eBay hợp lệ, tối đa 20 ký tự."];

        var aspects = new List<ProductAspectDto>();
        foreach (var aspect in request.Aspects ?? [])
        {
            if (string.IsNullOrWhiteSpace(aspect.Name) || string.IsNullOrWhiteSpace(aspect.Value))
            {
                continue;
            }

            var name = aspect.Name.Trim();
            var value = aspect.Value.Trim();
            if (name.Length > 100 || value.Length > 400)
            {
                errors["aspects"] = ["Tên thuộc tính tối đa 100 ký tự, giá trị tối đa 400 ký tự."];
                break;
            }

            aspects.Add(new ProductAspectDto { Name = name, Value = value });
        }

        if (errors.Count > 0)
        {
            throw new AppException(400, "Dữ liệu sản phẩm chưa hợp lệ.", "validation_error", errors);
        }

        var channel = CatalogRules.ParseChannel(request.Channel, product.Channel);
        var podKind = CatalogRules.ParsePodKind(channel, request.PodKind ?? (channel == CatalogChannel.Pod ? product.PodKind.ToString() : null));
        Guid? templateId = request.ListingTemplateId ?? product.ListingTemplateId;
        if (channel == CatalogChannel.Dropship)
        {
            templateId = null;
        }
        else if (templateId is Guid chosenTemplate)
        {
            var template = await _db.ListingTemplates.FirstOrDefaultAsync(
                t => t.Id == chosenTemplate && t.TeamId == product.TeamId && t.IsActive,
                cancellationToken);
            if (template is null || template.Channel != CatalogChannel.Pod)
            {
                throw new AppException(400, "Template listing không hợp lệ.", "validation_error",
                    new Dictionary<string, string[]> { ["listingTemplateId"] = ["Chọn template POD cùng team."] });
            }
        }

        var tags = request.Tags is null ? null : NormalizeTags(request.Tags, ParseStringList(product.TagsJson));
        if (request.AssigneeUserId is Guid assigneeId)
        {
            AccessRules.EnsureCanAssign(actor, assigneeId);
            await ValidateAssigneeAsync(_db, product.TeamId, assigneeId, cancellationToken);
        }
        if (tags is not null) product.TagsJson = JsonSerializer.Serialize(tags);
        if (request.AssigneeUserId is not null) product.AssigneeUserId = request.AssigneeUserId;

        product.Title = title;
        product.Sku = sku;
        product.Description = description;
        product.CostPrice = request.CostPrice;
        product.SalePrice = request.SalePrice;
        product.Currency = currency;
        product.Quantity = request.Quantity;
        product.Status = status;
        product.Channel = channel;
        product.PodKind = podKind;
        product.ListingTemplateId = templateId;
        if (categoryId is not null) product.CategoryId = categoryId.Length == 0 ? null : categoryId;
        if (marketplaceId is not null) product.MarketplaceId = marketplaceId;
        product.HasUserEdits = true;
        if (product.AiProcessingStatus == ProcessingStatus.Ready)
        {
            product.ContentReviewedAt = DateTimeOffset.UtcNow;
        }
        product.UpdatedAt = DateTimeOffset.UtcNow;

        var storedImages = await _db.ProductImages.Where(i => i.ProductId == product.Id)
            .OrderBy(i => i.SortOrder).ToListAsync(cancellationToken);
        var storedAspects = await _db.ProductAspects.Where(a => a.ProductId == product.Id)
            .ToListAsync(cancellationToken);

        var transaction = _db.Database.IsRelational()
            ? await _db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        try
        {
            _db.ProductImages.RemoveRange(storedImages);
            _db.ProductAspects.RemoveRange(storedAspects);
            foreach (var (url, index) in images.Select((url, index) => (url, index)))
            {
                // Giữ trạng thái rehost (Cloudflare/AiMain/Pending/Failed) và URL gốc của ảnh không đổi,
                // để việc sửa tay không biến ảnh chưa rehost thành "Original" rồi lọt lên eBay.
                var previous = storedImages.FirstOrDefault(i => string.Equals(i.Url, url, StringComparison.OrdinalIgnoreCase));
                _db.ProductImages.Add(new ProductImage
                {
                    Id = Guid.NewGuid(),
                    ProductId = product.Id,
                    Url = url,
                    OriginalUrl = previous?.OriginalUrl,
                    Processing = previous?.Processing ?? "Original",
                    SortOrder = index
                });
            }

            foreach (var (aspect, index) in aspects.Select((aspect, index) => (aspect, index)))
            {
                // Xóa-ghi lại không được làm mất nguồn crawl/AI của giá trị chưa sửa;
                // nguồn do server quyết định, không tin nhãn Source gửi từ client.
                var previous = storedAspects.FirstOrDefault(a => a.Name == aspect.Name && a.Value == aspect.Value);
                _db.ProductAspects.Add(new ProductAspect
                {
                    Id = Guid.NewGuid(),
                    ProductId = product.Id,
                    Name = aspect.Name,
                    Value = aspect.Value,
                    Source = previous?.Source ?? "user",
                    SortOrder = index
                });
            }

            await _db.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }
        }
        catch (Exception)
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
            }

            throw new AppException(500, "Không lưu được sản phẩm. Thử lại.", "save_failed");
        }
        finally
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync();
            }
        }

        return await GetAsync(actor, id, cancellationToken);
    }

    public async Task<ProductDto> ApplyTemplateAsync(User actor, Guid id, ApplyTemplateRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var product = await Visible(actor).FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (product is null)
        {
            throw new AppException(404, "Không tìm thấy sản phẩm.", "not_found");
        }

        var template = await _db.ListingTemplates.AsNoTracking().FirstOrDefaultAsync(
            t => t.Id == request.TemplateId && t.TeamId == product.TeamId && t.IsActive,
            cancellationToken);
        if (template is null || template.Channel != product.Channel)
        {
            throw new AppException(404, "Không tìm thấy template cùng kênh với sản phẩm.", "not_found");
        }

        // Dropship không có loại POD nên chỉ POD mới cần khớp 2D/3D/Poster.
        if (product.Channel == CatalogChannel.Pod && template.PodKind != product.PodKind)
        {
            throw new AppException(400, "Template không khớp loại POD của sản phẩm.", "validation_error",
                new Dictionary<string, string[]> { ["templateId"] = ["Chọn template cùng loại 2D/3D/Poster."] });
        }

        product.Title = CatalogRules.ClampTitle(CatalogRules.ApplyTokens(template.TitlePattern, product));
        product.Description = CatalogRules.ApplyTokens(template.DescriptionPattern, product);
        product.ListingTemplateId = template.Id;
        product.HasUserEdits = true;
        if (product.AiProcessingStatus == ProcessingStatus.Ready)
        {
            product.ContentReviewedAt = DateTimeOffset.UtcNow;
        }
        product.UpdatedAt = DateTimeOffset.UtcNow;

        var extras = JsonSerializer.Deserialize<List<ProductAspectDto>>(template.AspectsJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
        var storedAspects = await _db.ProductAspects.Where(a => a.ProductId == product.Id).ToListAsync(cancellationToken);
        foreach (var extra in extras.Where(a => !string.IsNullOrWhiteSpace(a.Name) && !string.IsNullOrWhiteSpace(a.Value)))
        {
            var existing = storedAspects.FirstOrDefault(a => a.Name.Equals(extra.Name, StringComparison.OrdinalIgnoreCase));
            if (existing is null)
            {
                _db.ProductAspects.Add(new ProductAspect
                {
                    Id = Guid.NewGuid(),
                    ProductId = product.Id,
                    Name = extra.Name.Trim(),
                    Value = extra.Value.Trim()
                });
            }
            else
            {
                existing.Value = extra.Value.Trim();
            }
        }

        await _db.SaveChangesAsync(cancellationToken);
        return await GetAsync(actor, id, cancellationToken);
    }

    private IQueryable<Product> Visible(User actor, IQueryable<Product>? source = null)
    {
        var query = source ?? _db.Products.AsQueryable();
        if (actor.Role == UserRole.SystemAdmin)
        {
            return query;
        }

        return actor.TeamId is null ? query.Where(_ => false) : query.Where(p => p.TeamId == actor.TeamId);
    }

    private static ProductDto ToDto(Product product) => new()
    {
        Id = product.Id,
        TeamId = product.TeamId,
        // User chuyển team không được làm lộ tên cho team cũ qua sản phẩm còn tham chiếu.
        AssigneeUserId = HasVisibleAssignee(product) ? product.AssigneeUserId : null,
        AssigneeName = HasVisibleAssignee(product) ? product.AssigneeUser!.DisplayName : null,
        Tags = ParseStringList(product.TagsJson),
        SourceProductId = product.SourceProduct?.Id,
        Source = product.SourceProduct?.Source,
        SourceUrl = product.SourceProduct?.SourceUrl,
        SourceFingerprint = product.SourceProduct?.Fingerprint,
        ImportedByUserId = product.SourceProduct?.ImportedByUserId,
        ImportedAt = product.SourceProduct?.CreatedAt,
        Channel = product.Channel.ToString(),
        PodKind = product.PodKind.ToString(),
        ListingTemplateId = product.ListingTemplateId,
        CategoryId = product.CategoryId,
        MarketplaceId = product.MarketplaceId,
        Sku = product.Sku,
        Title = product.Title,
        Description = product.Description,
        CostPrice = product.CostPrice,
        SalePrice = product.SalePrice,
        Currency = product.Currency,
        Quantity = product.Quantity,
        Status = product.Status.ToString(),
        HasUserEdits = product.HasUserEdits,
        ImageProcessingStatus = product.ImageProcessingStatus.ToString(),
        AiProcessingStatus = product.AiProcessingStatus.ToString(),
        EnrichmentStatus = ProductEnrichmentState.Status(product),
        ImageProcessingError = product.ImageProcessingError,
        AiProcessingError = product.AiProcessingError,
        AiSuggestedTitle = product.AiSuggestedTitle,
        AiSuggestedDescription = product.AiSuggestedDescription,
        AiSuggestedAspects = ProductEnrichmentService.ParseDictionary(product.AiSuggestedAspectsJson),
        AiWarnings = ParseStringList(product.AiWarningsJson),
        AiSuggestionSource = product.AiSuggestionSource,
        AiSuggestedAt = product.AiSuggestedAt,
        AiAppliedAt = product.AiAppliedAt,
        ContentReviewedAt = product.ContentReviewedAt,
        CanCreateListing = ProductEnrichmentState.CanCreateListing(product),
        UpdatedAt = product.UpdatedAt,
        Images = product.Images.OrderBy(i => i.SortOrder).Select(i => new ProductImageDto
        {
            Id = i.Id,
            Url = i.Url,
            OriginalUrl = i.OriginalUrl,
            Processing = i.Processing,
            SortOrder = i.SortOrder
        }).ToList(),
        Aspects = product.Aspects.OrderBy(a => a.SortOrder).Select(a => new ProductAspectDto
        {
            Name = a.Name, Value = a.Value, Source = a.Source, SortOrder = a.SortOrder
        }).ToList()
    };

    // SystemAdmin không thuộc team: vẫn hiện người nhập bằng API key, đúng quy tắc import.
    // Gán mới qua Save/Bulk vẫn bắt buộc chọn user active cùng team với sản phẩm.
    private static bool HasVisibleAssignee(Product product) => product.AssigneeUser is { } member
        && (member.TeamId == product.TeamId || (member.TeamId is null && member.Role == UserRole.SystemAdmin));

    public async Task<IReadOnlyList<ProductTagDto>> TagsAsync(User actor, string? channel, CancellationToken cancellationToken)
    {
        var query = Visible(actor);
        if (!string.IsNullOrWhiteSpace(channel))
        {
            var parsed = CatalogRules.ParseChannel(channel);
            query = query.Where(p => p.Channel == parsed);
        }
        var rows = await query.AsNoTracking().OrderBy(p => p.CreatedAt).Select(p => p.TagsJson).ToListAsync(cancellationToken);
        return rows.SelectMany(json => ParseStringList(json).Distinct(StringComparer.OrdinalIgnoreCase))
            .GroupBy(tag => tag, StringComparer.OrdinalIgnoreCase)
            .Select(group => new ProductTagDto { Tag = group.Key, Count = group.Count() })
            .OrderBy(item => item.Tag, StringComparer.OrdinalIgnoreCase).ToList();
    }

    internal static async Task ValidateAssigneeAsync(AppDbContext db, Guid teamId, Guid assigneeId, CancellationToken cancellationToken)
    {
        // Người nhận phải thuộc team của sản phẩm. Ngoại lệ SystemAdmin không team: Extension của quản trị viên
        // tự gán họ làm người phụ trách, nên lưu lại sản phẩm đó không được báo lỗi (khớp HasVisibleAssignee).
        if (!await db.Users.AnyAsync(u => u.Id == assigneeId && u.IsActive
                && (u.TeamId == teamId || (u.TeamId == null && u.Role == UserRole.SystemAdmin)), cancellationToken))
            throw new AppException(400, "Người phụ trách không hợp lệ.", "validation_error",
                new Dictionary<string, string[]> { ["assigneeUserId"] = ["Chọn người đang hoạt động trong cùng team với sản phẩm."] });
    }

    internal static List<string> NormalizeTags(IEnumerable<string> values, IEnumerable<string>? existing = null, bool limitCount = true)
    {
        var firstSpelling = (existing ?? []).Distinct(StringComparer.OrdinalIgnoreCase).ToDictionary(tag => tag, StringComparer.OrdinalIgnoreCase);
        var tags = new List<string>();
        foreach (var value in values)
        {
            var tag = System.Text.RegularExpressions.Regex.Replace(value ?? "", @"\s+", " ").Trim();
            if (tag.Length == 0) continue;
            if (tag.Length > 40)
                throw new AppException(400, "Mỗi tag tối đa 40 ký tự.", "validation_error", new Dictionary<string, string[]> { ["tags"] = ["Rút ngắn tag còn tối đa 40 ký tự."] });
            if (!tags.Contains(tag, StringComparer.OrdinalIgnoreCase)) tags.Add(firstSpelling.GetValueOrDefault(tag, tag));
        }
        if (limitCount && tags.Count > 20)
            throw new AppException(400, "Mỗi sản phẩm tối đa 20 tag.", "validation_error", new Dictionary<string, string[]> { ["tags"] = ["Chọn tối đa 20 tag."] });
        return tags;
    }

    internal static List<string> ParseStringList(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<string>>(json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}

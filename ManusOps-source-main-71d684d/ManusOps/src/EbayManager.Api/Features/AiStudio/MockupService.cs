using System.Text.Json;
using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Products;
using EbayManager.Api.Integrations.Images;
using EbayManager.Api.Integrations.Media;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.AiStudio;

public record MockupTemplateDto(
    Guid Id,
    string Name,
    string? Tags,
    JsonElement Design,
    string? ThumbnailUrl,
    bool IsBuiltIn,
    bool IsDefault,
    bool HasOverlay,
    int UsageCount,
    bool CanEdit,
    DateTimeOffset UpdatedAt);

public record SaveMockupTemplateRequest(string? Name, string? Tags, JsonElement? Design, string? Thumbnail);

public record MockupAssetDto(Guid Id, string Name, string Url, int Width, int Height, DateTimeOffset CreatedAt);

public record ProductMockupDto(Guid ImageId, string Url, IReadOnlyList<string> Images);

/// <summary>
/// AI Studio phần ảnh: thư viện template dùng chung (tạo / sửa / nhân bản / xóa / mặc định), thư viện ảnh (logo, badge, PNG từ Canva),
/// ảnh sản phẩm đã cắt viền cho trình dựng, và gắn / bỏ ảnh mockup làm ảnh chính (ảnh gốc giữ nguyên, lùi xuống sau).
/// </summary>
public class MockupService
{
    public const int MaxUploadBytes = 8_000_000;
    public const int MaxMockupBytes = 5_000_000;
    /// <summary>Trần ảnh của sản phẩm (UrlSafety cắt ảnh thừa khi lưu ở trình sửa sản phẩm) — mockup phải nằm trong trần này.</summary>
    public const int MaxProductImages = Common.Http.UrlSafety.MaxImages;
    public const string ProcessingMockup = "Mockup";

    private readonly AppDbContext _db;
    private readonly IMediaStore _media;
    private readonly IImageDownloader _downloader;
    private readonly IConfiguration _configuration;
    private readonly TimeProvider _time;

    public MockupService(AppDbContext db, IMediaStore media, IImageDownloader downloader, IConfiguration configuration, TimeProvider time)
    {
        _db = db;
        _media = media;
        _downloader = downloader;
        _configuration = configuration;
        _time = time;
    }

    public async Task<IReadOnlyList<MockupTemplateDto>> ListTemplatesAsync(User actor, CancellationToken cancellationToken)
    {
        var rows = await Templates(actor).AsNoTracking().Where(t => t.DeletedAt == null)
            .OrderByDescending(t => t.IsDefault).ThenByDescending(t => t.IsBuiltIn).ThenByDescending(t => t.UsageCount).ThenBy(t => t.Name)
            .ToListAsync(cancellationToken);
        return rows.Select(t => ToDto(t, actor)).ToList();
    }

    public async Task<MockupTemplateDto> CreateTemplateAsync(User actor, SaveMockupTemplateRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var design = MockupDesignRules.Parse(request.Design);
        await CheckDesignImagesAsync(actor, design, cancellationToken);
        var now = _time.GetUtcNow();
        var template = new MockupTemplate
        {
            Id = Guid.NewGuid(),
            Name = Name(request.Name),
            Tags = Tags(request.Tags),
            DesignJson = MockupDesignRules.Serialize(design),
            HasOverlay = MockupDesignRules.HasOverlay(design),
            CreatedByUserId = actor.Id,
            CreatedAt = now,
            UpdatedAt = now
        };
        template.ThumbnailUrl = await SaveThumbnailAsync(request.Thumbnail, null, template.Id, cancellationToken);
        _db.MockupTemplates.Add(template);
        Audit(actor, "mockup.template_created", template.Id, new { template.Name });
        await _db.SaveChangesAsync(cancellationToken);
        return ToDto(template, actor);
    }

    public async Task<MockupTemplateDto> UpdateTemplateAsync(User actor, Guid id, SaveMockupTemplateRequest request, CancellationToken cancellationToken)
    {
        var template = await EditableAsync(actor, id, cancellationToken);
        var design = MockupDesignRules.Parse(request.Design);
        await CheckDesignImagesAsync(actor, design, cancellationToken);
        template.Name = Name(request.Name);
        template.Tags = Tags(request.Tags);
        template.DesignJson = MockupDesignRules.Serialize(design);
        template.HasOverlay = MockupDesignRules.HasOverlay(design);
        if (request.Thumbnail is not null) template.ThumbnailUrl = await SaveThumbnailAsync(request.Thumbnail, template.ThumbnailUrl, template.Id, cancellationToken);
        template.UpdatedAt = _time.GetUtcNow();
        Audit(actor, "mockup.template_updated", template.Id, new { template.Name });
        await _db.SaveChangesAsync(cancellationToken);
        return ToDto(template, actor);
    }

    public async Task<MockupTemplateDto> DuplicateTemplateAsync(User actor, Guid id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var source = await Templates(actor).AsNoTracking().FirstOrDefaultAsync(t => t.Id == id && t.DeletedAt == null, cancellationToken)
            ?? throw new AppException(404, "Không tìm thấy template.", "not_found");
        var now = _time.GetUtcNow();
        var copy = new MockupTemplate
        {
            Id = Guid.NewGuid(),
            Name = Name($"{source.Name} (bản sao)"),
            Tags = source.Tags,
            DesignJson = source.DesignJson,
            HasOverlay = source.HasOverlay,
            ThumbnailUrl = source.ThumbnailUrl, // ảnh thu nhỏ dùng chung tới khi bản sao được lưu lại
            CreatedByUserId = actor.Id,
            CreatedAt = now,
            UpdatedAt = now
        };
        _db.MockupTemplates.Add(copy);
        Audit(actor, "mockup.template_duplicated", copy.Id, new { from = source.Id });
        await _db.SaveChangesAsync(cancellationToken);
        return ToDto(copy, actor);
    }

    public async Task DeleteTemplateAsync(User actor, Guid id, CancellationToken cancellationToken)
    {
        var template = await EditableAsync(actor, id, cancellationToken);
        template.DeletedAt = _time.GetUtcNow();
        if (template.IsDefault)
        {
            template.IsDefault = false;
            var fallback = await _db.MockupTemplates.FirstOrDefaultAsync(t => t.IsBuiltIn && t.DeletedAt == null && t.Id != template.Id, cancellationToken);
            if (fallback is not null) fallback.IsDefault = true;
        }

        Audit(actor, "mockup.template_deleted", template.Id, new { template.Name });
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<MockupTemplateDto> SetDefaultAsync(User actor, Guid id, CancellationToken cancellationToken)
    {
        // Thư viện dùng chung toàn hệ thống → chỉ quản trị hệ thống đổi mặc định (Admin một team không đổi thay cả hệ thống).
        if (actor.Role != UserRole.SystemAdmin) throw new AppException(403, "Chỉ quản trị hệ thống đặt template mặc định.", "forbidden");
        var template = await Templates(actor).FirstOrDefaultAsync(t => t.Id == id && t.DeletedAt == null, cancellationToken)
            ?? throw new AppException(404, "Không tìm thấy template.", "not_found");
        foreach (var other in await _db.MockupTemplates.Where(t => t.IsDefault && t.Id != id).ToListAsync(cancellationToken)) other.IsDefault = false;
        template.IsDefault = true;
        Audit(actor, "mockup.template_default", template.Id, new { template.Name });
        await _db.SaveChangesAsync(cancellationToken);
        return ToDto(template, actor);
    }

    public async Task<IReadOnlyList<MockupAssetDto>> ListAssetsAsync(User actor, CancellationToken cancellationToken) =>
        (await Assets(actor).AsNoTracking().Where(a => a.DeletedAt == null).OrderByDescending(a => a.CreatedAt).Take(500).ToListAsync(cancellationToken))
        .Select(ToDto).ToList();

    /// <summary>Tải ảnh vào thư viện (logo, badge, khung PNG 1600×1600 xuất từ Canva): đọc lại thành PNG ≤ 1600 px, lưu media/assets.</summary>
    public async Task<MockupAssetDto> UploadAssetAsync(User actor, IFormFile? file, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var bytes = await ReadUploadAsync(file, MaxUploadBytes, cancellationToken);
        var name = Name(Path.GetFileNameWithoutExtension(file!.FileName) is { Length: > 0 } stem ? stem : "Ảnh");
        var (png, width, height) = MockupImages.CleanAsset(bytes);
        var path = await _media.SaveAsync(png, "assets", "png", cancellationToken);
        var asset = new MockupAsset
        {
            Id = Guid.NewGuid(),
            Name = name,
            Path = path,
            Url = FileMediaStore.RelativeUrl(path),
            Width = width,
            Height = height,
            Bytes = png.LongLength,
            CreatedByUserId = actor.Id,
            CreatedAt = _time.GetUtcNow()
        };
        _db.MockupAssets.Add(asset);
        Audit(actor, "mockup.asset_uploaded", asset.Id, new { asset.Name, width, height });
        await _db.SaveChangesAsync(cancellationToken);
        return ToDto(asset);
    }

    public async Task DeleteAssetAsync(User actor, Guid id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var asset = await Assets(actor).FirstOrDefaultAsync(a => a.Id == id && a.DeletedAt == null, cancellationToken)
            ?? throw new AppException(404, "Không tìm thấy ảnh.", "not_found");
        // Template đang dùng ảnh này vẫn hiển thị (tệp giữ lại) — chỉ ẩn khỏi thư viện.
        asset.DeletedAt = _time.GetUtcNow();
        await _db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Ảnh sản phẩm (trong team) đã cắt viền nền → PNG cùng nguồn cho canvas. Chống SSRF bằng ImageDownloader.</summary>
    public async Task<(byte[] Png, bool WhiteBackground)> CutoutAsync(User actor, Guid productId, Guid imageId, CancellationToken cancellationToken)
    {
        var product = await VisibleProducts(actor).AsNoTracking().Include(p => p.Images).FirstOrDefaultAsync(p => p.Id == productId, cancellationToken)
            ?? throw new AppException(404, "Không tìm thấy sản phẩm.", "not_found");
        var image = product.Images.FirstOrDefault(i => i.Id == imageId) ?? throw new AppException(404, "Không tìm thấy ảnh.", "not_found");
        // Chỉ ảnh mockup do máy chủ tự lưu mới đọc trên đĩa (đường dẫn đã kiểm); mọi URL khác tải qua ImageDownloader (chống SSRF).
        var bytes = LocalPath(image) is { } local ? await _media.ReadAsync(local, ImageDownloader.MaxBytes, cancellationToken) : null;
        bytes ??= await _downloader.DownloadAsync(image.Url, cancellationToken);
        return MockupImages.Cutout(bytes);
    }

    /// <summary>
    /// Người dùng bấm "Dùng làm ảnh chính": ảnh 1600×1600 trình duyệt dựng → JPEG sạch trên VPS, thêm vào đầu danh sách ảnh (Processing = Mockup),
    /// ảnh gốc lùi xuống (giữ nguyên). Đã có mockup thì thay (xóa tệp cũ).
    /// </summary>
    public async Task<ProductMockupDto> ApplyMockupAsync(User actor, Guid productId, IFormFile? file, Guid? templateId, Guid? sourceImageId, string publicBase,
        CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var product = await VisibleProducts(actor).Include(p => p.Images).FirstOrDefaultAsync(p => p.Id == productId, cancellationToken)
            ?? throw new AppException(404, "Không tìm thấy sản phẩm.", "not_found");
        var source = sourceImageId is { } sid ? product.Images.FirstOrDefault(i => i.Id == sid) : null;
        if (sourceImageId is not null && source is null) throw new AppException(400, "Ảnh gốc không thuộc sản phẩm này.", "validation_error");
        var template = templateId is null ? null : await Templates(actor).FirstOrDefaultAsync(t => t.Id == templateId && t.DeletedAt == null, cancellationToken)
            ?? throw new AppException(404, "Không tìm thấy template.", "not_found");
        var jpeg = MockupImages.CleanMockup(await ReadUploadAsync(file, MaxMockupBytes, cancellationToken));

        var old = product.Images.Where(i => i.Processing == ProcessingMockup).ToList();
        if (product.Images.Count - old.Count >= MaxProductImages)
        {
            throw new AppException(400, $"Sản phẩm đã đủ {MaxProductImages} ảnh — bỏ bớt ảnh rồi thêm mockup.", "validation_error");
        }

        var path = await _media.SaveAsync(jpeg, $"mockups/{_time.GetUtcNow():yyyy}/{_time.GetUtcNow():MM}", "jpg", cancellationToken);
        var oldFiles = old.Select(LocalPath).ToList();
        foreach (var image in old)
        {
            product.Images.Remove(image);
            _db.ProductImages.Remove(image);
        }

        var order = 1;
        foreach (var image in product.Images.OrderBy(i => i.SortOrder)) image.SortOrder = order++;
        var mockup = new ProductImage
        {
            Id = Guid.NewGuid(),
            ProductId = product.Id,
            Url = $"{publicBase.TrimEnd('/')}{FileMediaStore.RelativeUrl(path)}",
            OriginalUrl = source?.OriginalUrl ?? source?.Url,
            Processing = ProcessingMockup,
            SortOrder = 0
        };
        _db.ProductImages.Add(mockup);
        product.UpdatedAt = _time.GetUtcNow();
        if (template is not null && !template.IsBuiltIn) template.UsageCount++;
        await UpdateListingOrdersAsync(product.Id, old.Select(i => i.Id).ToHashSet(), mockup.Id, cancellationToken);
        Audit(actor, "ai_studio.mockup_applied", product.Id, new { templateId, sourceImageId, replaced = old.Count });
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            _media.Delete(path); // DB không lưu được → bỏ tệp mới, giữ tệp cũ
            throw;
        }

        foreach (var oldFile in oldFiles) _media.Delete(oldFile); // chỉ xóa tệp cũ khi DB đã trỏ sang ảnh mới
        return new ProductMockupDto(mockup.Id, mockup.Url, await ImagesAsync(product.Id, cancellationToken));
    }

    /// <summary>Bỏ ảnh mockup: xóa ảnh (và tệp), các ảnh gốc về lại thứ tự cũ.</summary>
    public async Task<IReadOnlyList<string>> RemoveMockupAsync(User actor, Guid productId, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var product = await VisibleProducts(actor).Include(p => p.Images).FirstOrDefaultAsync(p => p.Id == productId, cancellationToken)
            ?? throw new AppException(404, "Không tìm thấy sản phẩm.", "not_found");
        var mockups = product.Images.Where(i => i.Processing == ProcessingMockup).ToList();
        if (mockups.Count == 0) return await ImagesAsync(product.Id, cancellationToken);
        var files = mockups.Select(LocalPath).ToList();
        foreach (var image in mockups)
        {
            product.Images.Remove(image);
            _db.ProductImages.Remove(image);
        }

        var order = 0;
        foreach (var image in product.Images.OrderBy(i => i.SortOrder)) image.SortOrder = order++;
        product.UpdatedAt = _time.GetUtcNow();
        await UpdateListingOrdersAsync(product.Id, mockups.Select(i => i.Id).ToHashSet(), null, cancellationToken);
        Audit(actor, "ai_studio.mockup_removed", product.Id, new { removed = mockups.Count });
        await _db.SaveChangesAsync(cancellationToken);
        foreach (var file in files) _media.Delete(file);
        return await ImagesAsync(product.Id, cancellationToken);
    }

    /// <summary>
    /// Listing có thứ tự ảnh riêng (ImageOrderJson): bỏ ID mockup cũ, đặt mockup mới đầu danh sách (người dùng vừa chọn làm ảnh chính) — không thì
    /// listing ghim thứ tự sẽ bỏ qua mockup, hoặc mất ảnh khi mockup cũ bị thay.
    /// </summary>
    private async Task UpdateListingOrdersAsync(Guid productId, IReadOnlySet<Guid> removed, Guid? added, CancellationToken cancellationToken)
    {
        var listings = await _db.Listings.Where(l => l.ProductId == productId && l.ImageOrderJson != null).ToListAsync(cancellationToken);
        foreach (var listing in listings)
        {
            List<Guid> ids;
            try
            {
                ids = JsonSerializer.Deserialize<List<Guid>>(listing.ImageOrderJson!) ?? [];
            }
            catch (JsonException)
            {
                continue;
            }

            if (ids.Count == 0) continue;
            ids.RemoveAll(removed.Contains);
            if (added is { } id) ids.Insert(0, id);
            listing.ImageOrderJson = JsonSerializer.Serialize(ids);
        }
    }

    /// <summary>Đường dẫn tệp trên đĩa của ảnh mockup do máy chủ tự lưu (Processing = Mockup); ảnh khác (URL người dùng / nhà cung cấp) → null.</summary>
    private static string? LocalPath(ProductImage image) =>
        image.Processing == ProcessingMockup && Uri.TryCreate(image.Url, UriKind.Absolute, out var uri)
            ? FileMediaStore.RelativeFromUrl(image.Url, [uri.Authority])
            : null;

    /// <summary>Gốc URL công khai cho ảnh eBay tải: PUBLIC_URL, không có thì theo yêu cầu (sau proxy: https://manusops.com).</summary>
    public string PublicBase(HttpRequest request) =>
        !string.IsNullOrWhiteSpace(_configuration["PUBLIC_URL"]) ? _configuration["PUBLIC_URL"]!.Trim().TrimEnd('/') : $"{request.Scheme}://{request.Host}{request.PathBase}";

    private async Task<IReadOnlyList<string>> ImagesAsync(Guid productId, CancellationToken cancellationToken) =>
        await _db.ProductImages.AsNoTracking().Where(i => i.ProductId == productId).OrderBy(i => i.SortOrder).Select(i => i.Url).ToListAsync(cancellationToken);

    private IQueryable<MockupTemplate> Templates(User actor) =>
        _db.MockupTemplates.Where(t => t.IsBuiltIn || actor.Role == UserRole.SystemAdmin || t.CreatedByUserId == actor.Id ||
            (actor.Role == UserRole.TeamAdmin || actor.Role == UserRole.Accountant) && actor.TeamId != null && _db.Users.Any(u => u.Id == t.CreatedByUserId && u.TeamId == actor.TeamId));

    private IQueryable<MockupAsset> Assets(User actor) =>
        _db.MockupAssets.Where(a => actor.Role == UserRole.SystemAdmin || a.CreatedByUserId == actor.Id ||
            (actor.Role == UserRole.TeamAdmin || actor.Role == UserRole.Accountant) && actor.TeamId != null && _db.Users.Any(u => u.Id == a.CreatedByUserId && u.TeamId == actor.TeamId));

    private async Task CheckDesignImagesAsync(User actor, MockupDesign design, CancellationToken cancellationToken)
    {
        var urls = design.Layers.Where(l => l.Type == "image" && l.Src != null).Select(l => l.Src!).Distinct().ToList();
        if (urls.Count == 0) return;
        var allowed = await Assets(actor).Where(a => a.DeletedAt == null && urls.Contains(a.Url)).Select(a => a.Url).ToListAsync(cancellationToken);
        allowed.AddRange(await Templates(actor).Where(t => t.DeletedAt == null && t.ThumbnailUrl != null && urls.Contains(t.ThumbnailUrl)).Select(t => t.ThumbnailUrl!).ToListAsync(cancellationToken));
        if (urls.Except(allowed).Any()) throw new AppException(404, "Không tìm thấy ảnh trong thư viện của bạn.", "not_found");
    }

    public async Task<byte[]?> ReadVisibleMediaAsync(User? actor, string path, CancellationToken cancellationToken)
    {
        var url = "/media/" + path;
        if (FileMediaStore.RelativeFromUrl(url) != path) return null;
        bool visible;
        if (path.StartsWith("mockups/", StringComparison.Ordinal))
        {
            var images = _db.ProductImages.Where(i => i.Processing == ProcessingMockup && i.Url.EndsWith(url));
            if (actor != null) visible = await images.AnyAsync(cancellationToken);
            else
            {
                var published = await (from image in images join listing in _db.Listings on image.ProductId equals listing.ProductId
                    where listing.Status == ListingStatus.Publishing || listing.Status == ListingStatus.Published
                    select new { image.Id, Listing = listing }).ToListAsync(cancellationToken);
                visible = published.Any(x => Listings.ListingContent.ImageOrder(x.Listing) is not { Count: > 0 } order || order.Contains(x.Id));
            }
        }
        else if (actor == null) return null;
        else if (path.StartsWith("assets/", StringComparison.Ordinal))
            visible = await Assets(actor).AnyAsync(a => a.Path == path, cancellationToken);
        else if (path.StartsWith("templates/", StringComparison.Ordinal))
            visible = await Templates(actor).AnyAsync(t => t.DeletedAt == null && t.ThumbnailUrl == url, cancellationToken);
        else return null;
        return visible ? await _media.ReadAsync(path, MaxUploadBytes, cancellationToken) : null;
    }

    private IQueryable<Product> VisibleProducts(User actor)
    {
        var query = _db.Products.AsQueryable();
        if (actor.Role == UserRole.SystemAdmin) return query;
        return actor.TeamId is null ? query.Where(_ => false) : query.Where(p => p.TeamId == actor.TeamId);
    }

    private async Task<MockupTemplate> EditableAsync(User actor, Guid id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var template = await Templates(actor).FirstOrDefaultAsync(t => t.Id == id && t.DeletedAt == null, cancellationToken)
            ?? throw new AppException(404, "Không tìm thấy template.", "not_found");
        if (template.IsBuiltIn) throw new AppException(403, "Template có sẵn không sửa / xóa được — bấm Nhân bản rồi sửa bản sao.", "forbidden");
        if (!CanEdit(template, actor)) throw new AppException(403, "Chỉ người tạo hoặc quản trị hệ thống sửa / xóa được template này.", "forbidden");
        return template;
    }

    private static bool CanEdit(MockupTemplate template, User actor) =>
        !template.IsBuiltIn && actor.Role != UserRole.Accountant && (template.CreatedByUserId == actor.Id || actor.Role is UserRole.SystemAdmin or UserRole.TeamAdmin);

    /// <summary>Ảnh thu nhỏ dạng data URL (trình duyệt xuất từ canvas) → JPEG ≤ 600 px trong media/templates; xóa ảnh cũ của chính template.</summary>
    private async Task<string?> SaveThumbnailAsync(string? dataUrl, string? previous, Guid templateId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(dataUrl)) return previous;
        var comma = dataUrl.IndexOf(',');
        if (!dataUrl.StartsWith("data:image/", StringComparison.Ordinal) || comma < 0 || dataUrl.Length > 1_500_000)
        {
            throw new AppException(400, "Ảnh thu nhỏ không hợp lệ.", "validation_error");
        }

        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(dataUrl[(comma + 1)..]);
        }
        catch (FormatException)
        {
            throw new AppException(400, "Ảnh thu nhỏ không hợp lệ.", "validation_error");
        }

        var path = await _media.SaveAsync(MockupImages.CleanThumbnail(bytes), "templates", "jpg", cancellationToken);
        // Ảnh cũ có thể đang được bản sao dùng chung → chỉ xóa khi không template nào khác trỏ tới.
        if (previous is not null && !await _db.MockupTemplates.AnyAsync(t => t.ThumbnailUrl == previous && t.Id != templateId, cancellationToken))
        {
            _media.Delete(FileMediaStore.RelativeFromUrl(previous));
        }

        return FileMediaStore.RelativeUrl(path);
    }

    private static async Task<byte[]> ReadUploadAsync(IFormFile? file, int maxBytes, CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0) throw new AppException(400, "Chưa chọn tệp ảnh.", "validation_error");
        if (file.Length > maxBytes) throw new AppException(400, $"Ảnh tối đa {maxBytes / 1_000_000} MB.", "validation_error");
        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, cancellationToken);
        return buffer.ToArray();
    }

    private static string Name(string? name)
    {
        var value = string.Join(' ', (name ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (value.Length == 0) throw new AppException(400, "Cần tên.", "validation_error", new Dictionary<string, string[]> { ["name"] = ["Nhập tên."] });
        return value.Length <= 80 ? value : value[..80];
    }

    private static string? Tags(string? tags)
    {
        var value = string.Join(", ", (tags ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().Take(10));
        return value.Length == 0 ? null : value.Length <= 200 ? value : value[..200];
    }

    private void Audit(User actor, string action, Guid entityId, object metadata) => _db.AuditLogs.Add(new AuditLog
    {
        Id = Guid.NewGuid(),
        ActorUserId = actor.Id,
        Action = action,
        EntityType = action.StartsWith("ai_studio.", StringComparison.Ordinal) ? "Product" : action.Contains("asset", StringComparison.Ordinal) ? "MockupAsset" : "MockupTemplate",
        EntityId = entityId.ToString(),
        MetadataJson = JsonSerializer.Serialize(metadata),
        CreatedAt = _time.GetUtcNow()
    });

    private static MockupTemplateDto ToDto(MockupTemplate t, User actor) => new(t.Id, t.Name, t.Tags,
        JsonSerializer.Deserialize<JsonElement>(t.DesignJson), t.ThumbnailUrl, t.IsBuiltIn, t.IsDefault, t.HasOverlay, t.UsageCount, CanEdit(t, actor), t.UpdatedAt);

    private static MockupAssetDto ToDto(MockupAsset a) => new(a.Id, a.Name, a.Url, a.Width, a.Height, a.CreatedAt);
}

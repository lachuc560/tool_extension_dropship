using System.Text.Json;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Ebay;
using EbayManager.Api.Features.Products.Aspects;
using EbayManager.Api.Integrations.Ebay;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Products;

public class MapProductAspectsRequest
{
    public string? MarketplaceId { get; set; }
    public string? CategoryId { get; set; }
}

public class ProductAspectMappingDto : AspectMappingResult
{
    public string CategoryId { get; init; } = string.Empty;
    public string MarketplaceId { get; init; } = "EBAY_US";
    public IReadOnlyList<CategoryAspect> Aspects { get; init; } = [];
    public List<string> MissingRequired { get; init; } = [];
    public string Label => "Đề xuất — chưa lưu";
}

public class ProductAspectMappingService(AppDbContext db, EbayTaxonomyService taxonomy)
{
    public async Task<ProductAspectMappingDto> MapAsync(User actor, Guid productId, MapProductAspectsRequest request, CancellationToken ct)
    {
        var query = db.Products.AsNoTracking().Include(p => p.Aspects).Include(p => p.SourceProduct).AsQueryable();
        if (actor.Role != UserRole.SystemAdmin)
            query = actor.TeamId is null ? query.Where(_ => false) : query.Where(p => p.TeamId == actor.TeamId);
        var product = await query.FirstOrDefaultAsync(p => p.Id == productId, ct)
            ?? throw new AppException(404, "Không tìm thấy sản phẩm.", "not_found");
        var metadata = await taxonomy.GetAspectsAsync(actor,
            string.IsNullOrWhiteSpace(request.MarketplaceId) ? product.MarketplaceId : request.MarketplaceId,
            string.IsNullOrWhiteSpace(request.CategoryId) ? product.CategoryId : request.CategoryId,
            ct, allowShopFallback: false);

        var warnings = metadata.Warnings.ToList();
        // Liên kết nguồn sai team không được trở thành đường đọc chéo dữ liệu, kể cả khi DB có dữ liệu cũ lỗi.
        var source = product.SourceProduct?.TeamId == product.TeamId ? product.SourceProduct : null;
        var current = product.Aspects.OrderBy(a => a.SortOrder).ThenBy(a => a.Id)
            .Select(a => new AspectInput(a.Name, a.Value, a.Source)).ToList();
        var snapshot = new List<AspectInput>();
        if (!string.IsNullOrWhiteSpace(source?.ItemSpecificsJson))
        {
            try
            {
                var pairs = JsonSerializer.Deserialize<Dictionary<string, string>>(source.ItemSpecificsJson);
                snapshot.AddRange((pairs ?? []).Where(x => x.Value is not null).Select(x => new AspectInput(x.Key, x.Value)));
            }
            catch (JsonException)
            {
                // Snapshot lỗi không làm hỏng toàn bộ preview; vẫn có thể dùng Product.Aspects hiện hữu.
                warnings.Add("Chưa đọc được thuộc tính snapshot nguồn; đang dùng các thuộc tính hiện có của sản phẩm.");
            }
        }
        var inputs = current.Concat(snapshot).DistinctBy(x => (AspectNameNormalizer.Normalize(x.Name), x.Value)).ToList();
        var identifiers = IdentifierExtractor.Extract(inputs, source?.SourceUrl,
            string.IsNullOrWhiteSpace(source?.Title) ? product.Title : source.Title,
            string.IsNullOrWhiteSpace(source?.Description) ? product.Description : source.Description);
        var mapped = AspectMapper.Map(source?.Source ?? "", inputs, metadata.Aspects, identifiers, current);
        var filled = mapped.Mapped.Select(x => AspectNameNormalizer.Normalize(x.AspectName)).ToHashSet();
        var missing = metadata.Aspects.Where(AspectMapper.IsRequired)
            .Where(x => !filled.Contains(AspectNameNormalizer.Normalize(x.Name))).Select(x => x.Name).ToList();
        if (missing.Count > 0) warnings.Add("Còn thiếu thuộc tính bắt buộc. Hãy bổ sung và duyệt trước khi lưu.");
        // Toàn bộ Product/SourceProduct được đọc AsNoTracking; chỉ cache công khai của E1 được phép cập nhật.
        return new ProductAspectMappingDto
        {
            CategoryId = metadata.CategoryId, MarketplaceId = metadata.MarketplaceId, Aspects = metadata.Aspects,
            Mapped = mapped.Mapped, Unmapped = mapped.Unmapped, Dropped = mapped.Dropped, MissingRequired = missing,
            Warnings = warnings.Concat(mapped.Warnings).Distinct().ToList()
        };
    }
}

using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Products;

public class ProductVariantDto
{
    public Guid Id { get; set; }
    public string Size { get; set; } = string.Empty;
    public string Color { get; set; } = string.Empty;
    public string Sku { get; set; } = string.Empty;
    public decimal SalePrice { get; set; }
    public decimal? ListPrice { get; set; }
    public decimal? CostPrice { get; set; }
    public int Quantity { get; set; }
    public string? ImageUrl { get; set; }
    public int SortOrder { get; set; }
}

public class SaveVariantsRequest
{
    public List<ProductVariantDto> Variants { get; set; } = [];
}

public class ProductVariantsService
{
    private readonly AppDbContext _db;

    public ProductVariantsService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<ProductVariantDto>> ListAsync(User actor, Guid productId, CancellationToken cancellationToken)
    {
        await RequireProductAsync(actor, productId, cancellationToken);
        var rows = await _db.ProductVariants.AsNoTracking()
            .Where(v => v.ProductId == productId)
            .OrderBy(v => v.SortOrder).ThenBy(v => v.Sku)
            .ToListAsync(cancellationToken);
        return rows.Select(ToDto).ToList();
    }

    /// <summary>Lưu ma trận biến thể: thay toàn bộ danh sách (matrix save một lần).</summary>
    public async Task<IReadOnlyList<ProductVariantDto>> ReplaceAsync(User actor, Guid productId, SaveVariantsRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var product = await RequireProductAsync(actor, productId, cancellationToken);
        var incoming = request.Variants ?? [];
        if (incoming.Count > 200)
        {
            throw new AppException(400, "Tối đa 200 biến thể mỗi product.", "validation_error");
        }

        var errors = new Dictionary<string, string[]>();
        var seenSkus = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < incoming.Count; index++)
        {
            var variant = incoming[index];
            var sku = variant.Sku?.Trim().ToUpperInvariant() ?? string.Empty;
            if (sku.Length < 3) errors[$"variants[{index}].sku"] = ["SKU biến thể phải từ 3 ký tự."];
            else if (!seenSkus.Add(sku)) errors[$"variants[{index}].sku"] = [$"SKU {sku} bị trùng trong danh sách."];
            if (variant.SalePrice <= 0) errors[$"variants[{index}].salePrice"] = ["Giá bán phải lớn hơn 0."];
            if (variant.Quantity < 0) errors[$"variants[{index}].quantity"] = ["Tồn không được âm."];
            if ((variant.Size?.Trim().Length ?? 0) > 40) errors[$"variants[{index}].size"] = ["Size tối đa 40 ký tự."];
            if ((variant.Color?.Trim().Length ?? 0) > 40) errors[$"variants[{index}].color"] = ["Màu tối đa 40 ký tự."];
        }

        if (errors.Count > 0)
        {
            throw new AppException(400, "Danh sách biến thể chưa hợp lệ.", "validation_error", errors);
        }

        var existing = await _db.ProductVariants.Where(v => v.ProductId == productId).ToListAsync(cancellationToken);
        _db.ProductVariants.RemoveRange(existing);
        var now = DateTimeOffset.UtcNow;
        foreach (var (variant, index) in incoming.Select((v, i) => (v, i)))
        {
            _db.ProductVariants.Add(new ProductVariant
            {
                Id = Guid.NewGuid(),
                ProductId = productId,
                Size = variant.Size?.Trim() ?? string.Empty,
                Color = variant.Color?.Trim() ?? string.Empty,
                Sku = variant.Sku!.Trim().ToUpperInvariant(),
                SalePrice = variant.SalePrice,
                ListPrice = variant.ListPrice,
                CostPrice = variant.CostPrice,
                Quantity = variant.Quantity,
                ImageUrl = string.IsNullOrWhiteSpace(variant.ImageUrl) ? null : variant.ImageUrl.Trim(),
                SortOrder = index,
                UpdatedAt = now
            });
        }

        product.HasUserEdits = true;
        product.UpdatedAt = now;
        _db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = actor.Id,
            Action = "product.variants",
            EntityType = nameof(Product),
            EntityId = productId.ToString(),
            MetadataJson = System.Text.Json.JsonSerializer.Serialize(new { count = incoming.Count }),
            CreatedAt = now
        });
        await _db.SaveChangesAsync(cancellationToken);
        return await ListAsync(actor, productId, cancellationToken);
    }

    private async Task<Product> RequireProductAsync(User actor, Guid productId, CancellationToken cancellationToken)
    {
        var query = _db.Products.AsQueryable();
        if (actor.Role != UserRole.SystemAdmin)
        {
            query = actor.TeamId is null ? query.Where(_ => false) : query.Where(p => p.TeamId == actor.TeamId);
        }

        var product = await query.FirstOrDefaultAsync(p => p.Id == productId, cancellationToken);
        if (product is null)
        {
            throw new AppException(404, "Không tìm thấy sản phẩm.", "not_found");
        }

        return product;
    }

    private static ProductVariantDto ToDto(ProductVariant variant) => new()
    {
        Id = variant.Id,
        Size = variant.Size,
        Color = variant.Color,
        Sku = variant.Sku,
        SalePrice = variant.SalePrice,
        ListPrice = variant.ListPrice,
        CostPrice = variant.CostPrice,
        Quantity = variant.Quantity,
        ImageUrl = variant.ImageUrl,
        SortOrder = variant.SortOrder
    };
}

[Microsoft.AspNetCore.Mvc.ApiController]
[Microsoft.AspNetCore.Mvc.Route("api/products/{productId:guid}/variants")]
[Microsoft.AspNetCore.Authorization.Authorize]
public class ProductVariantsController : Microsoft.AspNetCore.Mvc.ControllerBase
{
    private readonly ProductVariantsService _variants;
    private readonly CurrentUserService _currentUser;

    public ProductVariantsController(ProductVariantsService variants, CurrentUserService currentUser)
    {
        _variants = variants;
        _currentUser = currentUser;
    }

    [Microsoft.AspNetCore.Mvc.HttpGet]
    public async Task<Microsoft.AspNetCore.Mvc.ActionResult<IReadOnlyList<ProductVariantDto>>> List(Guid productId, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _variants.ListAsync(actor, productId, cancellationToken));
    }

    [Microsoft.AspNetCore.Mvc.HttpPut]
    public async Task<Microsoft.AspNetCore.Mvc.ActionResult<IReadOnlyList<ProductVariantDto>>> Replace(
        Guid productId,
        [Microsoft.AspNetCore.Mvc.FromBody] SaveVariantsRequest request,
        CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _variants.ReplaceAsync(actor, productId, request, cancellationToken));
    }
}

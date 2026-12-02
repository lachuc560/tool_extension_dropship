using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Finance;

public class CogsEntryDto
{
    public Guid Id { get; set; }
    public Guid ProductId { get; set; }
    public decimal CostPrice { get; set; }
    public string Currency { get; set; } = "USD";
    public DateTimeOffset EffectiveFrom { get; set; }
    public string? Note { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public class CreateCogsEntryRequest
{
    public decimal CostPrice { get; set; }
    public string? Currency { get; set; }
    public DateTimeOffset? EffectiveFrom { get; set; }
    public string? Note { get; set; }
}

public class CogsService
{
    private readonly AppDbContext _db;

    public CogsService(AppDbContext db)
    {
        _db = db;
    }

    /// <summary>
    /// COGS hiệu lực tại một thời điểm = dòng có EffectiveFrom muộn nhất nhưng &lt;= thời điểm đó.
    /// Sửa giá hôm nay không đổi COGS của đơn đã đặt trước EffectiveFrom mới.
    /// </summary>
    public static decimal? ResolveEffective(IEnumerable<CogsEntry> entries, DateTimeOffset at) =>
        entries
            .Where(e => e.EffectiveFrom <= at)
            .OrderByDescending(e => e.EffectiveFrom)
            .ThenByDescending(e => e.CreatedAt)
            .Select(e => (decimal?)e.CostPrice)
            .FirstOrDefault();

    public async Task<IReadOnlyList<CogsEntryDto>> ListAsync(User actor, Guid productId, CancellationToken cancellationToken)
    {
        AccessRules.EnsureFinanceAccess(actor);
        var product = await VisibleProductAsync(actor, productId, cancellationToken);
        var rows = await _db.CogsEntries.AsNoTracking()
            .Where(e => e.ProductId == product.Id)
            .OrderByDescending(e => e.EffectiveFrom)
            .ToListAsync(cancellationToken);
        return rows.Select(ToDto).ToList();
    }

    public async Task<CogsEntryDto> CreateAsync(User actor, Guid productId, CreateCogsEntryRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureFinanceAccess(actor);
        var product = await VisibleProductAsync(actor, productId, cancellationToken);
        if (request.CostPrice <= 0)
        {
            throw new AppException(400, "Giá vốn phải lớn hơn 0.", "validation_error",
                new Dictionary<string, string[]> { ["costPrice"] = ["Nhập số dương."] });
        }

        var currency = (request.Currency ?? product.Currency).Trim().ToUpperInvariant();
        if (currency.Length != 3)
        {
            throw new AppException(400, "Currency không hợp lệ.", "validation_error",
                new Dictionary<string, string[]> { ["currency"] = ["Mã 3 ký tự, ví dụ USD."] });
        }

        var entry = new CogsEntry
        {
            Id = Guid.NewGuid(),
            TeamId = product.TeamId,
            ProductId = product.Id,
            CostPrice = request.CostPrice,
            Currency = currency,
            EffectiveFrom = request.EffectiveFrom ?? DateTimeOffset.UtcNow,
            Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
            CreatedByUserId = actor.Id,
            CreatedAt = DateTimeOffset.UtcNow
        };
        _db.CogsEntries.Add(entry);

        // Product.CostPrice giữ vai trò "giá vốn hiện hành" cho các màn có sẵn
        var entries = await _db.CogsEntries.Where(e => e.ProductId == product.Id).ToListAsync(cancellationToken);
        entries.Add(entry);
        var effectiveNow = ResolveEffective(entries, DateTimeOffset.UtcNow);
        if (effectiveNow is decimal current)
        {
            product.CostPrice = current;
            product.UpdatedAt = DateTimeOffset.UtcNow;
        }

        _db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = actor.Id,
            Action = "cogs.create",
            EntityType = "Product",
            EntityId = product.Id.ToString(),
            MetadataJson = System.Text.Json.JsonSerializer.Serialize(new { entry.CostPrice, entry.Currency, entry.EffectiveFrom }),
            CreatedAt = DateTimeOffset.UtcNow
        });
        await _db.SaveChangesAsync(cancellationToken);
        return ToDto(entry);
    }

    private async Task<Product> VisibleProductAsync(User actor, Guid productId, CancellationToken cancellationToken)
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

    private static CogsEntryDto ToDto(CogsEntry entry) => new()
    {
        Id = entry.Id,
        ProductId = entry.ProductId,
        CostPrice = entry.CostPrice,
        Currency = entry.Currency,
        EffectiveFrom = entry.EffectiveFrom,
        Note = entry.Note,
        CreatedByUserId = entry.CreatedByUserId,
        CreatedAt = entry.CreatedAt
    };
}

[Microsoft.AspNetCore.Mvc.ApiController]
[Microsoft.AspNetCore.Mvc.Route("api/products/{productId:guid}/cogs")]
[Microsoft.AspNetCore.Authorization.Authorize]
public class CogsEntriesController : Microsoft.AspNetCore.Mvc.ControllerBase
{
    private readonly CogsService _cogs;
    private readonly CurrentUserService _currentUser;

    public CogsEntriesController(CogsService cogs, CurrentUserService currentUser)
    {
        _cogs = cogs;
        _currentUser = currentUser;
    }

    [Microsoft.AspNetCore.Mvc.HttpGet]
    public async Task<Microsoft.AspNetCore.Mvc.ActionResult<IReadOnlyList<CogsEntryDto>>> List(Guid productId, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _cogs.ListAsync(actor, productId, cancellationToken));
    }

    [Microsoft.AspNetCore.Mvc.HttpPost]
    public async Task<Microsoft.AspNetCore.Mvc.ActionResult<CogsEntryDto>> Create(
        Guid productId,
        [Microsoft.AspNetCore.Mvc.FromBody] CreateCogsEntryRequest request,
        CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _cogs.CreateAsync(actor, productId, request, cancellationToken));
    }
}

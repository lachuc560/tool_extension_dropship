using System.Text.Json;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.SourceProducts;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Trending;

/// <summary>
/// walmart.com chặn truy cập từ Việt Nam (Minsu chốt 2026-10-11) → extension không mở được trang Walmart. Sản phẩm Walmart đã "Chọn" và đã có mã
/// thì máy chủ nhập thẳng vào Kho nguồn của người chọn bằng dữ liệu ZIK (tên, giá, ảnh Walmart lúc tìm). Mỗi lần thử ghi một việc "import"
/// (Xong / Thất bại kèm lý do) để xem ở tab AI agent và không thử lại liên tục; thất bại thì 1 ngày sau thử lại (ZIK có thể đã có giá / ảnh).
/// </summary>
public class WalmartZikImporter
{
    public const int PerRun = 10;
    public const string ImportedBy = "Máy chủ (dữ liệu ZIK)";
    public static readonly TimeSpan RetryAfter = TimeSpan.FromDays(1);

    private readonly AppDbContext _db;
    private readonly SourceProductService _sourceProducts;
    private readonly ILogger<WalmartZikImporter> _logger;
    private readonly TimeProvider _time;

    public WalmartZikImporter(AppDbContext db, SourceProductService sourceProducts, ILogger<WalmartZikImporter> logger, TimeProvider time)
    {
        _db = db;
        _sourceProducts = sourceProducts;
        _logger = logger;
        _time = time;
    }

    /// <summary>Dòng chờ máy chủ nhập: Walmart, đã có mã, đang "Chọn", có người chọn, chưa vào kho.</summary>
    public static bool Waiting(TrendingItem item) =>
        item.Supplier == TrendingSupplier.Walmart && item.SupplierItemId is not null && item.Status == TrendingStatus.Shortlisted
        && item.SourceProductId is null && item.StatusChangedByUserId is not null;

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow();
        var retryBefore = now - RetryAfter;
        var items = await _db.TrendingItems
            .Where(i => i.Supplier == TrendingSupplier.Walmart && i.SupplierItemId != null && i.Status == TrendingStatus.Shortlisted
                && i.SourceProductId == null && i.StatusChangedByUserId != null
                && !_db.AgentTasks.Any(t => t.Type == AgentTaskType.Import && t.TrendingItemId == i.Id && t.CreatedAt > retryBefore))
            .OrderBy(i => i.StatusChangedAt)
            .Take(PerRun)
            .ToListAsync(cancellationToken);

        var imported = 0;
        foreach (var item in items)
        {
            var (error, sourceId) = await ImportAsync(item, cancellationToken);
            var done = error is null;
            if (done)
            {
                imported++;
                // Bình thường TrendingImportLinker đã gắn; nó lỗi (chỉ ghi log) thì gắn ở đây để không nhập trùng sau 1 ngày.
                var row = await _db.TrendingItems.FirstAsync(i => i.Id == item.Id, cancellationToken);
                if (row.Status == TrendingStatus.Shortlisted && row.SourceProductId is null)
                {
                    row.Status = TrendingStatus.Imported;
                    row.SourceProductId = sourceId;
                    row.StatusChangedAt = now;
                }
            }

            _db.AgentTasks.Add(new AgentTask
            {
                Id = Guid.NewGuid(),
                Type = AgentTaskType.Import,
                Priority = 10,
                TrendingItemId = item.Id,
                KeywordId = item.ResearchKeywordId,
                PayloadJson = JsonSerializer.Serialize(new { url = TrendingMapper.WalmartUrl(item.SupplierItemId!), supplier = "Walmart", supplierItemId = item.SupplierItemId, via = "zik" }),
                CreatedAt = now,
                RequestedByUserId = item.StatusChangedByUserId,
                Status = done ? AgentTaskStatus.Done : AgentTaskStatus.Failed,
                CompletedAt = now,
                CompletedBy = ImportedBy,
                Error = error,
                Attempts = 1
            });
            await _db.SaveChangesAsync(cancellationToken);
        }

        return imported;
    }

    /// <summary>Trả (null, id sản phẩm nguồn) khi đã nhập (dòng trending được <see cref="TrendingImportLinker"/> chuyển "Đã nhập"), ngược lại (lý do, null).</summary>
    private async Task<(string? Error, Guid? SourceId)> ImportAsync(TrendingItem item, CancellationToken cancellationToken)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == item.StatusChangedByUserId && u.IsActive, cancellationToken);
        if (user is null) return ("Người bấm Chọn không còn hoạt động — bấm Chọn lại.", null);
        var teamId = await TeamOfAsync(user, cancellationToken);
        if (teamId is null) return ("Không xác định được team để nhập — gán team cho người dùng hoặc tạo khóa extension.", null);
        if (item.SupplierPrice is not > 0) return ("ZIK chưa có giá Walmart — thử lại sau.", null);
        if (item.SupplierImageUrl is null) return ("ZIK chưa có ảnh Walmart — thử lại sau.", null);

        var request = new ImportSourceProductRequest
        {
            Source = "Walmart",
            SourceProductId = item.SupplierItemId!,
            SourceUrl = TrendingMapper.WalmartUrl(item.SupplierItemId!),
            Title = item.SupplierTitle ?? item.EbayTitle ?? string.Empty,
            Price = item.SupplierPrice.Value,
            Images = [item.SupplierImageUrl],
            Channel = "Dropship",
            Raw = JsonSerializer.SerializeToElement(new
            {
                from = "ZIK FindItemOnWalmart",
                ebayItemId = item.EbayItemId,
                priceAt = item.SupplierPriceAt,
                inStock = item.SupplierInStock
            })
        };

        try
        {
            var result = await _sourceProducts.ImportAsync(user, teamId.Value, request, cancellationToken);
            return (null, result.SourceProductId);
        }
        catch (AppException ex)
        {
            // Lần nhập lỗi (vd. trùng SKU) có thể để lại bản ghi Added trong DbContext → bỏ hết trước khi ghi việc Thất bại.
            _db.ChangeTracker.Clear();
            _logger.LogWarning("Không nhập được hàng Walmart {ItemId} cho dòng trending {TrendingItemId}: {Message}", item.SupplierItemId, item.Id, ex.Message);
            var details = ex.FieldErrors is { Count: > 0 } fields ? " " + string.Join(" ", fields.SelectMany(f => f.Value)) : string.Empty;
            return (TrendingMapper.Trim(ex.Message + details, 500), null);
        }
    }

    /// <summary>Team của người chọn; quản trị hệ thống không thuộc team thì lấy team của khóa extension mới nhất, hoặc team duy nhất.</summary>
    private async Task<Guid?> TeamOfAsync(User user, CancellationToken cancellationToken)
    {
        if (user.TeamId is { } team) return team;
        var keyTeam = await _db.UserApiKeys.Where(k => k.UserId == user.Id && k.RevokedAt == null)
            .OrderByDescending(k => k.CreatedAt).Select(k => (Guid?)k.TeamId).FirstOrDefaultAsync(cancellationToken);
        if (keyTeam is not null) return keyTeam;
        var teams = await _db.Teams.Select(t => t.Id).Take(2).ToListAsync(cancellationToken);
        return teams.Count == 1 ? teams[0] : null;
    }
}

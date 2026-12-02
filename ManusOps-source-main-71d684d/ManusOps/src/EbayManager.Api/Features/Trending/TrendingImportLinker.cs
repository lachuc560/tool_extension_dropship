using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Trending;

/// <summary>
/// Gọi sau khi extension nhập một sản phẩm nguồn: dòng trending cùng nhà cung cấp + cùng mã (ASIN / mã Walmart / mã AliExpress)
/// tự sang "Đã nhập" và gắn SourceProduct. Không bao giờ làm hỏng lần nhập — lỗi chỉ ghi log.
/// </summary>
public class TrendingImportLinker
{
    private readonly AppDbContext _db;
    private readonly ILogger<TrendingImportLinker> _logger;

    public TrendingImportLinker(AppDbContext db, ILogger<TrendingImportLinker> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task LinkAsync(SourceProduct source, CancellationToken cancellationToken)
    {
        try
        {
            var suppliers = Suppliers(source.Source);
            var id = source.SourceProductId.Trim();
            if (suppliers.Length == 0 || id.Length == 0) return;
            if (source.Source == "Amazon") id = id.ToUpperInvariant();

            var items = await _db.TrendingItems
                .Where(x => x.SupplierItemId == id && suppliers.Contains(x.Supplier) && x.Status != TrendingStatus.Imported)
                .ToListAsync(cancellationToken);
            if (items.Count == 0) return;

            var now = DateTimeOffset.UtcNow;
            foreach (var item in items)
            {
                // Người nhập hàng từ đề xuất của agent = người đã quyết định → ghi như một lần duyệt.
                if (item.Status == TrendingStatus.Proposed)
                {
                    item.ReviewedAt = now;
                    item.ReviewedByUserId = source.ImportedByUserId;
                }

                item.Status = TrendingStatus.Imported;
                item.SourceProductId = source.Id;
                item.StatusChangedAt = now;
                item.StatusChangedByUserId = source.ImportedByUserId;
            }

            // Đã vào kho (nhập tay hay extension tự nhập): đóng việc nhập kho đang mở để không nhập trùng.
            var itemIds = items.Select(i => (Guid?)i.Id).ToList();
            foreach (var task in await _db.AgentTasks
                         .Where(t => t.Type == AgentTaskType.Import && itemIds.Contains(t.TrendingItemId)
                             && (t.Status == AgentTaskStatus.Queued || t.Status == AgentTaskStatus.Leased))
                         .ToListAsync(cancellationToken))
            {
                task.Status = AgentTaskStatus.Done;
                task.CompletedAt = now;
                task.CompletedBy = "Nhập kho";
                task.LeaseUntil = null;
                task.Version = Guid.NewGuid();
            }

            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Không gắn được sản phẩm nguồn {SourceProductId} với danh sách trending", source.Id);
        }
    }

    private static TrendingSupplier[] Suppliers(string source) => source switch
    {
        "Amazon" => [TrendingSupplier.AmazonUS, TrendingSupplier.AmazonUK],
        "Walmart" => [TrendingSupplier.Walmart],
        "AliExpress" => [TrendingSupplier.AliExpress],
        _ => []
    };
}

using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Trending.Research;

public record AmazonFound(string Asin, string? Title, decimal? Price, string? ImageUrl, decimal? Rating, int? Reviews, bool? Prime, bool? InStock);

/// <summary>Ghi hàng Amazon US tìm được (ZIK "Find item on Amazon" hoặc agent) vào một sản phẩm trending — một chỗ cho mọi nguồn.</summary>
public static class SupplierMatch
{
    public static Task<bool> ApplyAmazonAsync(AppDbContext db, TrendingItem item, AmazonFound found, string foundBy, DateTimeOffset now, CancellationToken cancellationToken) =>
        ApplyAsync(db, item, TrendingSupplier.AmazonUS, found, foundBy, now, cancellationToken);

    /// <summary>Hàng Walmart (found.Asin = mã Walmart).</summary>
    public static Task<bool> ApplyWalmartAsync(AppDbContext db, TrendingItem item, AmazonFound found, string foundBy, DateTimeOffset now, CancellationToken cancellationToken) =>
        ApplyAsync(db, item, TrendingSupplier.Walmart, found, foundBy, now, cancellationToken);

    /// <summary>
    /// Chỉ ghi vào dòng chưa nhập kho, nhà cung cấp Unknown / AmazonUS / Walmart chưa có mã; bỏ qua khi listing đã có dòng cùng nhà cung cấp
    /// (không tạo trùng). Trả true khi đã ghi. Không lưu DB — người gọi lưu.
    /// </summary>
    private static async Task<bool> ApplyAsync(AppDbContext db, TrendingItem item, TrendingSupplier supplier, AmazonFound found, string foundBy, DateTimeOffset now, CancellationToken cancellationToken)
    {
        item.SupplierCheckedAt = now;
        if (item.Status == TrendingStatus.Imported || item.Supplier is not (TrendingSupplier.Unknown or TrendingSupplier.AmazonUS or TrendingSupplier.Walmart)) return false;
        if (item.SupplierItemId is not null && item.Supplier != supplier) return false;
        if (item.Supplier != supplier
            && await db.TrendingItems.AnyAsync(i => i.Supplier == supplier && i.EbayItemId == item.EbayItemId && i.Id != item.Id, cancellationToken))
        {
            return false;
        }

        item.Supplier = supplier;
        item.SupplierItemId = found.Asin;
        item.SupplierUrl = supplier == TrendingSupplier.Walmart ? TrendingMapper.WalmartUrl(found.Asin) : TrendingMapper.AmazonUrl(supplier, found.Asin);
        item.SupplierTitle = TrendingMapper.Trim(found.Title, 500) ?? item.SupplierTitle;
        TrendingMapper.SetSupplierPrice(item, found.Price, now);
        item.SupplierImageUrl = TrendingMapper.SafeImage(found.ImageUrl) ?? item.SupplierImageUrl;
        item.SupplierRating = found.Rating is >= 0 and <= 5 ? Math.Round(found.Rating.Value, 2) : item.SupplierRating;
        item.SupplierReviews = found.Reviews is >= 0 ? found.Reviews : item.SupplierReviews;
        item.SupplierPrime = found.Prime ?? item.SupplierPrime;
        item.SupplierInStock = found.InStock ?? item.SupplierInStock;
        item.SupplierFoundBy = TrendingMapper.Trim(foundBy, 100);
        AgentTaskService.EstimateProfit(item);
        await RescoreAsync(db, item, cancellationToken);
        return true;
    }

    /// <summary>Tính lại điểm một sản phẩm (kèm điểm keyword gốc nếu có).</summary>
    public static async Task RescoreAsync(AppDbContext db, TrendingItem item, CancellationToken cancellationToken)
    {
        var keywordScore = item.ResearchKeywordId is { } kid
            ? await db.ResearchKeywords.Where(k => k.Id == kid).Select(k => k.Score).FirstOrDefaultAsync(cancellationToken)
            : null;
        item.Score = ResearchScoring.ProductScore(item, keywordScore);
    }

    /// <summary>
    /// Cập nhật hằng ngày cho hàng đã có mã (ASIN / mã Walmart): chỉ nhận khi ZIK trả đúng mã đó (ghép hàng khác thì giữ giá cũ kèm mốc cũ).
    /// Giá đổi thì tính lại lãi / ROI theo giá mới. Trả true khi đã cập nhật.
    /// </summary>
    public static async Task<bool> RefreshSupplierAsync(AppDbContext db, TrendingItem item, AmazonFound found, DateTimeOffset now, CancellationToken cancellationToken)
    {
        item.SupplierCheckedAt = now;
        if (!string.Equals(found.Asin, item.SupplierItemId, StringComparison.OrdinalIgnoreCase)) return false;
        var before = item.SupplierPrice;
        TrendingMapper.SetSupplierPrice(item, found.Price, now);
        item.SupplierPrime = found.Prime ?? item.SupplierPrime;
        item.SupplierInStock = found.InStock ?? item.SupplierInStock;
        item.SupplierRating = found.Rating is >= 0 and <= 5 ? Math.Round(found.Rating.Value, 2) : item.SupplierRating;
        item.SupplierReviews = found.Reviews is >= 0 ? found.Reviews : item.SupplierReviews;
        if (item.SupplierPrice != before || item.Profit is null)
        {
            item.Profit = null;
            item.RoiPercent = null;
            AgentTaskService.EstimateProfit(item);
        }

        await RescoreAsync(db, item, cancellationToken);
        return true;
    }
}

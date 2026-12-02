using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Analytics;

/// <summary>
/// Ghi công đơn cho người làm listing (không theo shop được gán, không theo người phụ trách đơn).
/// Dòng đơn → listing cùng cửa hàng: theo mã item eBay (ItemId = Listing.EbayListingId), không có thì theo SKU
/// (SKU listing hoặc SKU biến thể của sản phẩm). Đơn nhiều dòng: tính cho người làm dòng có giá trị lớn nhất.
/// Listing đăng ngoài app (không có trong hệ thống) → null = "Chưa rõ người làm".
/// </summary>
public static class ListingAttribution
{
    public const string UnknownKey = "none";
    public const string UnknownLabel = "Chưa rõ người làm";

    /// <summary>orders phải tải kèm Lines. Trả về: mã đơn → người tạo listing (null khi không nối được).</summary>
    public static async Task<Dictionary<Guid, Guid?>> BuildAsync(AppDbContext db, IReadOnlyCollection<EbayOrder> orders, CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, Guid?>();
        if (orders.Count == 0) return result;

        var accountIds = orders.Select(o => o.EbayAccountId).Distinct().ToList();
        var lines = orders.SelectMany(o => o.Lines).ToList();
        var itemIds = lines.Where(l => !string.IsNullOrWhiteSpace(l.ItemId)).Select(l => l.ItemId!).Distinct().ToList();
        var skus = lines.Where(l => !string.IsNullOrWhiteSpace(l.Sku)).Select(l => l.Sku!.Trim().ToUpperInvariant()).Distinct().ToList();

        var byItem = (await db.Listings.AsNoTracking()
                .Where(l => accountIds.Contains(l.EbayAccountId) && l.EbayListingId != null && itemIds.Contains(l.EbayListingId))
                .Select(l => new { l.EbayAccountId, ItemId = l.EbayListingId!, l.CreatedByUserId, l.CreatedAt })
                .ToListAsync(cancellationToken))
            .GroupBy(l => (l.EbayAccountId, l.ItemId))
            .ToDictionary(g => g.Key, g => g.OrderByDescending(l => l.CreatedAt).First().CreatedByUserId);

        // SKU: listing.Sku trực tiếp, hoặc SKU biến thể (đơn nhiều size/màu ghi SKU biến thể).
        var listingsBySku = await db.Listings.AsNoTracking()
            .Where(l => accountIds.Contains(l.EbayAccountId) && skus.Contains(l.Sku.ToUpper()))
            .Select(l => new { l.EbayAccountId, Sku = l.Sku.ToUpper(), l.CreatedByUserId, l.CreatedAt })
            .ToListAsync(cancellationToken);
        var variants = await db.ProductVariants.AsNoTracking()
            .Where(v => skus.Contains(v.Sku.ToUpper()))
            .Select(v => new { v.ProductId, Sku = v.Sku.ToUpper() })
            .ToListAsync(cancellationToken);
        var variantProductIds = variants.Select(v => v.ProductId).Distinct().ToList();
        var listingsByProduct = variantProductIds.Count == 0
            ? []
            : await db.Listings.AsNoTracking()
                .Where(l => accountIds.Contains(l.EbayAccountId) && variantProductIds.Contains(l.ProductId))
                .Select(l => new { l.EbayAccountId, l.ProductId, l.CreatedByUserId, l.CreatedAt })
                .ToListAsync(cancellationToken);

        var bySku = new Dictionary<(Guid, string), (Guid UserId, DateTimeOffset CreatedAt)>();
        void AddSku(Guid accountId, string sku, Guid userId, DateTimeOffset createdAt)
        {
            if (!bySku.TryGetValue((accountId, sku), out var existing) || createdAt > existing.CreatedAt) bySku[(accountId, sku)] = (userId, createdAt);
        }

        foreach (var listing in listingsBySku) AddSku(listing.EbayAccountId, listing.Sku, listing.CreatedByUserId, listing.CreatedAt);
        foreach (var variant in variants)
        {
            foreach (var listing in listingsByProduct.Where(l => l.ProductId == variant.ProductId))
            {
                if (!bySku.ContainsKey((listing.EbayAccountId, variant.Sku))) AddSku(listing.EbayAccountId, variant.Sku, listing.CreatedByUserId, listing.CreatedAt);
            }
        }

        foreach (var order in orders)
        {
            Guid? creator = null;
            foreach (var line in order.Lines.OrderByDescending(l => l.Price * Math.Max(1, l.Quantity)))
            {
                if (!string.IsNullOrWhiteSpace(line.ItemId) && byItem.TryGetValue((order.EbayAccountId, line.ItemId), out var byItemUser))
                {
                    creator = byItemUser;
                    break;
                }

                if (!string.IsNullOrWhiteSpace(line.Sku) && bySku.TryGetValue((order.EbayAccountId, line.Sku.Trim().ToUpperInvariant()), out var bySkuUser))
                {
                    creator = bySkuUser.UserId;
                    break;
                }
            }

            result[order.Id] = creator;
        }

        return result;
    }
}

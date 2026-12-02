using System.Text.Json;
using EbayManager.Api.Entities;
using EbayManager.Api.Common.Text;

namespace EbayManager.Api.Features.Listings;

public static class ListingContent
{
    public static ListingVariantTextGuard TextGuard(Product product) => new(product.Title, product.Description,
        product.Aspects.Where(a => !string.IsNullOrWhiteSpace(a.Value)).Select(a => $"{a.Name}={a.Value}"));
    public static string EffectiveTitle(Listing listing) => listing.Title ?? listing.Product.Title;
    public static string? EffectiveDescription(Listing listing) => listing.Description ?? listing.Product.Description;
    public static IReadOnlyList<Guid>? ImageOrder(Listing listing)
    {
        if (string.IsNullOrWhiteSpace(listing.ImageOrderJson)) return null;
        try { return JsonSerializer.Deserialize<List<Guid>>(listing.ImageOrderJson); }
        catch (JsonException) { return []; }
    }
    public static IReadOnlyList<ProductImage> EffectiveImages(Listing listing)
    {
        var order = ImageOrder(listing);
        if (order is not { Count: > 0 }) return listing.Product.Images.OrderBy(i => i.SortOrder).ToList();
        var images = listing.Product.Images.ToDictionary(i => i.Id);
        // Danh sách riêng là đầy đủ: không tự thêm lại ảnh người dùng đã bỏ chọn.
        return order.Distinct().Where(images.ContainsKey).Select(id => images[id]).ToList();
    }
}

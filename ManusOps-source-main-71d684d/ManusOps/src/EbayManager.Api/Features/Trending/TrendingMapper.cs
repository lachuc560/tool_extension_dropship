using System.Text.RegularExpressions;
using EbayManager.Api.Entities;
using EbayManager.Api.Integrations.Zik;

namespace EbayManager.Api.Features.Trending;

/// <summary>Chuyển dòng ZIK thành TrendingItem và gộp lần thấy mới vào dòng đã có (không xóa dữ liệu nhà cung cấp đã biết).</summary>
internal static partial class TrendingMapper
{
    public static TrendingSupplier Supplier(string? zikCode) => zikCode?.Trim().ToUpperInvariant() switch
    {
        "US" => TrendingSupplier.AmazonUS,
        "UK" => TrendingSupplier.AmazonUK,
        "WAL" => TrendingSupplier.Walmart,
        "ALI" => TrendingSupplier.AliExpress,
        _ => TrendingSupplier.Unknown
    };

    public static string EbayUrl(string itemId) => $"https://www.ebay.com/itm/{itemId}";

    public static TrendingItem FromTrending(ZikTrendingProduct product)
    {
        var asin = ValidAsin(product.Asin);
        return new TrendingItem
        {
            Supplier = TrendingSupplier.AmazonUS,
            SupplierItemId = asin,
            SupplierUrl = asin is null ? null : AmazonUrl(TrendingSupplier.AmazonUS, asin),
            EbayItemId = product.EbayItemId,
            EbayUrl = EbayUrl(product.EbayItemId),
            EbayTitle = Trim(product.Title, 500),
            EbayPrice = product.Price,
            EbayImageUrl = SafeImage(product.ImageUrl),
            EbaySeller = Trim(product.Seller, 120),
            Sales = product.Sales,
            TotalSold = product.TotalSold,
            Profit = product.Profit,
            IsFire = product.IsFire,
            Origin = TrendingOrigin.ZikTrending
        };
    }

    public static TrendingItem FromAutopilot(ZikAutopilotRow row, ZikAutopilotScan scan)
    {
        var supplier = Supplier(string.IsNullOrEmpty(row.Supplier) ? scan.Supplier : row.Supplier);
        var supplierUrl = SafeSupplierUrl(row.SupplierUrl);
        var supplierId = supplier is TrendingSupplier.AmazonUS or TrendingSupplier.AmazonUK
            ? ValidAsin(row.Asin) ?? ValidAsin(SupplierIdFromUrl(supplier, supplierUrl))
            : Trim(row.Asin ?? SupplierIdFromUrl(supplier, supplierUrl), 40);
        if (supplierUrl is null && supplierId is not null && supplier is TrendingSupplier.AmazonUS or TrendingSupplier.AmazonUK)
        {
            supplierUrl = AmazonUrl(supplier, supplierId);
        }

        return new TrendingItem
        {
            Supplier = supplier,
            SupplierItemId = supplierId,
            SupplierUrl = supplierUrl,
            SupplierTitle = Trim(row.SupplierTitle, 500),
            SupplierPrice = row.SupplierPrice,
            SupplierImageUrl = SafeImage(row.SupplierImageUrl),
            EbayItemId = row.EbayItemId,
            // Luôn tự dựng từ mã listing (chỉ chữ số) — không dùng link ZIK đưa để tránh link lạ.
            EbayUrl = EbayUrl(row.EbayItemId),
            EbayTitle = Trim(row.EbayTitle, 500),
            EbayPrice = row.EbayPrice,
            EbayImageUrl = SafeImage(row.EbayImageUrl),
            Sales = row.Sales,
            SalesWindowDays = scan.DateRange,
            Competition = row.Competition,
            Profit = row.Profit,
            RoiPercent = row.RoiPercent,
            SellThroughPercent = row.SellThroughPercent,
            SuccessRatePercent = row.SuccessRatePercent,
            Origin = TrendingOrigin.ZikAutopilot,
            OriginRef = scan.ScanId
        };
    }

    /// <summary>Thứ hạng nguồn: nguồn có đủ dữ liệu nhà cung cấp hơn thắng (Autopilot > Trending > Agent > Seller > Keyword).</summary>
    public static int Rank(TrendingOrigin origin) => origin switch
    {
        TrendingOrigin.ZikAutopilot => 5,
        TrendingOrigin.ZikTrending => 4,
        TrendingOrigin.Agent => 3,
        TrendingOrigin.ZikSeller => 2,
        TrendingOrigin.ZikExplorer => 2, // bán 30 ngày từng listing — cùng nghĩa số của Competitor Research
        TrendingOrigin.ZikBestSelling => 0, // số 48 giờ: chỉ điền chỗ trống, không đè số 30 ngày
        _ => 1
    };

    /// <summary>
    /// Gộp lần thấy mới: dữ liệu nhà cung cấp cũ giữ khi lần mới thiếu; số liệu bán chỉ thay khi nguồn mới cùng hạng trở lên
    /// (số bán của Category Research khác nghĩa số bán 30 ngày của Autopilot) — nguồn thấp hơn chỉ điền chỗ trống. Status không đổi.
    /// </summary>
    public static void Merge(TrendingItem existing, TrendingItem seen, DateTimeOffset now)
    {
        existing.SupplierItemId = seen.SupplierItemId ?? existing.SupplierItemId;
        existing.SupplierUrl = seen.SupplierUrl ?? existing.SupplierUrl;
        existing.SupplierTitle = seen.SupplierTitle ?? existing.SupplierTitle;
        SetSupplierPrice(existing, seen.SupplierPrice, now);
        existing.SupplierImageUrl = seen.SupplierImageUrl ?? existing.SupplierImageUrl;
        existing.EbayUrl = string.IsNullOrEmpty(seen.EbayUrl) ? existing.EbayUrl : seen.EbayUrl;
        existing.EbayTitle = seen.EbayTitle ?? existing.EbayTitle;
        existing.EbayPrice = seen.EbayPrice ?? existing.EbayPrice;
        existing.EbayImageUrl = seen.EbayImageUrl ?? existing.EbayImageUrl;
        existing.EbaySeller = seen.EbaySeller ?? existing.EbaySeller;
        existing.Upc = seen.Upc ?? existing.Upc;
        existing.ResearchKeywordId ??= seen.ResearchKeywordId;
        existing.OriginKeyword ??= seen.OriginKeyword;

        var seenRank = Rank(seen.Origin);
        var existingRank = Rank(existing.Origin);
        if (seenRank >= existingRank)
        {
            if (seen.Sales is { } sales && sales != existing.Sales)
            {
                if (seenRank == existingRank && existing.Sales is not null) existing.PreviousSales = existing.Sales;
                existing.Sales = sales;
                existing.SalesUpdatedAt = now;
            }

            existing.Sales7d = seen.Sales7d ?? existing.Sales7d;
            existing.SalesWindowDays = seen.Sales is null ? existing.SalesWindowDays : seen.SalesWindowDays;
            existing.TotalSold = seen.TotalSold ?? existing.TotalSold;
            existing.Competition = seen.Competition ?? existing.Competition;
            existing.Profit = seen.Profit ?? existing.Profit;
            existing.RoiPercent = seen.RoiPercent ?? existing.RoiPercent;
            existing.SellThroughPercent = seen.SellThroughPercent ?? existing.SellThroughPercent;
            existing.SuccessRatePercent = seen.SuccessRatePercent ?? existing.SuccessRatePercent;
            existing.Origin = seen.Origin;
            existing.OriginRef = seen.OriginRef;
        }
        else
        {
            if (existing.Sales is null && seen.Sales is not null)
            {
                existing.Sales = seen.Sales;
                existing.SalesWindowDays = seen.SalesWindowDays;
                existing.SalesUpdatedAt = now;
            }

            existing.Sales7d ??= seen.Sales7d;
            existing.TotalSold ??= seen.TotalSold;
            existing.Competition ??= seen.Competition;
            existing.Profit ??= seen.Profit;
            existing.RoiPercent ??= seen.RoiPercent;
            existing.SellThroughPercent ??= seen.SellThroughPercent;
            existing.SuccessRatePercent ??= seen.SuccessRatePercent;
        }

        if (seen.Origin == TrendingOrigin.ZikTrending) existing.IsFire = seen.IsFire;
    }

    /// <summary>Listing của Category Research. ZIK nhận ra listing đang dropship từ Amazon/Walmart/Ali thì ghi nhà cung cấp (chưa có mã hàng).</summary>
    public static TrendingItem FromKeywordListing(ZikResearchListing listing, ResearchKeyword keyword) => new()
    {
        Supplier = listing.IsAmazonDropship ? TrendingSupplier.AmazonUS
            : listing.IsWalmartDropship ? TrendingSupplier.Walmart
            : listing.IsAliDropship ? TrendingSupplier.AliExpress
            : TrendingSupplier.Unknown,
        EbayItemId = listing.ItemId,
        EbayUrl = EbayUrl(listing.ItemId),
        EbayTitle = Trim(listing.Title, 500),
        EbayPrice = listing.Price,
        EbayImageUrl = SafeImage(listing.ImageUrl),
        EbaySeller = Trim(listing.Seller, 120),
        Upc = listing.Upc,
        Sales = listing.Sales,
        Origin = TrendingOrigin.ZikKeyword,
        ResearchKeywordId = keyword.Id,
        OriginKeyword = keyword.Keyword
    };

    public static TrendingItem FromSellerListing(ZikSellerListing listing, ZikSellerResearch seller) => new()
    {
        Supplier = seller.IsAmazonDropship ? TrendingSupplier.AmazonUS
            : seller.IsWalmartDropship ? TrendingSupplier.Walmart
            : seller.IsAliDropship ? TrendingSupplier.AliExpress
            : TrendingSupplier.Unknown,
        EbayItemId = listing.ItemId,
        EbayUrl = EbayUrl(listing.ItemId),
        EbayTitle = Trim(listing.Title, 500),
        EbayPrice = listing.Price,
        EbayImageUrl = SafeImage(listing.ImageUrl),
        EbaySeller = Trim(seller.SellerName, 120),
        Sales = listing.Sales30d,
        Sales7d = listing.Sales7d,
        SalesWindowDays = listing.Sales30d is null ? null : 30,
        TotalSold = listing.QuantitySold,
        Origin = TrendingOrigin.ZikSeller
    };

    /// <summary>Ghi giá nguồn kèm thời điểm; giá đổi thì giữ giá cũ để hiện tăng/giảm. Giá rỗng / vô lý thì bỏ qua.</summary>
    public static void SetSupplierPrice(TrendingItem item, decimal? price, DateTimeOffset now)
    {
        if (price is not (> 0 and < 100_000)) return;
        var rounded = Math.Round(price.Value, 2);
        if (item.SupplierPrice is { } old && old != rounded) item.SupplierPreviousPrice = old;
        item.SupplierPrice = rounded;
        item.SupplierPriceAt = now;
    }

    public static TrendingItem FromExplorer(ZikExplorerItem item) => new()
    {
        Supplier = item.IsAmazonUs ? TrendingSupplier.AmazonUS
            : item.IsWalmart ? TrendingSupplier.Walmart
            : item.IsAli ? TrendingSupplier.AliExpress
            : TrendingSupplier.Unknown,
        EbayItemId = item.ItemId,
        EbayUrl = EbayUrl(item.ItemId),
        EbayTitle = Trim(item.Title, 500),
        EbayPrice = item.Price,
        EbayImageUrl = SafeImage(item.ImageUrl),
        EbaySeller = Trim(item.Seller, 120),
        Sales = item.Sales30d,
        Sales7d = item.Sales7d,
        SalesWindowDays = item.Sales30d is null ? null : 30,
        Origin = TrendingOrigin.ZikExplorer
    };

    public static TrendingItem FromTerapeak(Research.TerapeakListingInput listing, ResearchKeyword keyword) => new()
    {
        Supplier = TrendingSupplier.Unknown,
        EbayItemId = listing.ItemId!,
        EbayUrl = EbayUrl(listing.ItemId!),
        EbayTitle = Trim(listing.Title, 500),
        EbayPrice = listing.Price is { } p ? Math.Round(p, 2) : null,
        EbayImageUrl = SafeImage(listing.ImageUrl),
        Sales = listing.Sold,
        SalesWindowDays = 90,
        ResearchKeywordId = keyword.Id,
        OriginKeyword = Trim(keyword.Keyword, 200),
        Origin = TrendingOrigin.Terapeak
    };

    public static TrendingItem FromBestSelling(ZikBestSellingItem item) => new()
    {
        Supplier = TrendingSupplier.Unknown,
        EbayItemId = item.ItemId,
        EbayUrl = EbayUrl(item.ItemId),
        EbayTitle = Trim(item.Title, 500),
        EbayPrice = item.Price,
        EbayImageUrl = SafeImage(item.ImageUrl),
        EbaySeller = Trim(item.Seller, 120),
        Sales = item.Sales48h,
        SalesWindowDays = item.Sales48h is null ? null : 2,
        Origin = TrendingOrigin.ZikBestSelling
    };

    private static string? SupplierIdFromUrl(TrendingSupplier supplier, string? url)
    {
        if (string.IsNullOrEmpty(url)) return null;
        var match = supplier switch
        {
            TrendingSupplier.Walmart => WalmartId().Match(url),
            TrendingSupplier.AliExpress => AliId().Match(url),
            _ => AmazonAsin().Match(url)
        };
        return match.Success ? match.Groups[1].Value : null;
    }

    private static readonly string[] SupplierHosts = ["amazon.com", "amazon.co.uk", "walmart.com", "aliexpress.com", "aliexpress.us"];

    public static string WalmartUrl(string itemId) => $"https://www.walmart.com/ip/{itemId}";

    public static string AmazonUrl(TrendingSupplier supplier, string asin) =>
        supplier == TrendingSupplier.AmazonUK ? $"https://www.amazon.co.uk/dp/{asin}" : $"https://www.amazon.com/dp/{asin}";

    public static string? ValidAsin(string? value)
    {
        var asin = value?.Trim().ToUpperInvariant();
        return asin is { Length: 10 } && asin.All(char.IsAsciiLetterOrDigit) ? asin : null;
    }

    /// <summary>Chỉ nhận link https thuộc tên miền nhà cung cấp — link từ ZIK (bên thứ ba) có thể trỏ đi nơi khác.</summary>
    public static string? SafeSupplierUrl(string? url)
    {
        if (url is null || url.Length > 2000 || !Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return null;
        var host = uri.Host.ToLowerInvariant();
        return SupplierHosts.Any(allowed => host == allowed || host.EndsWith("." + allowed, StringComparison.Ordinal)) ? uri.AbsoluteUri : null;
    }

    public static string? SafeImage(string? url) =>
        url is not null && url.Length <= 2000 && Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? url : null;

    public static string? Trim(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Length <= max ? value : value[..max];

    [GeneratedRegex(@"/dp/([A-Z0-9]{10})", RegexOptions.IgnoreCase)]
    private static partial Regex AmazonAsin();

    [GeneratedRegex(@"/ip/(?:[^/]+/)?(\d{5,})")]
    private static partial Regex WalmartId();

    [GeneratedRegex(@"/item/(\d{6,})")]
    private static partial Regex AliId();
}

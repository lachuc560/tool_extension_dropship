using EbayManager.Api.Entities;

namespace EbayManager.Api.Features.Trending.Research;

/// <summary>
/// Điểm "nên bán" 0–100 — một chỗ duy nhất để chỉnh trọng số sau khi xem số thật (spec phần 2 §4.3).
/// Keyword: ưu tiên số Terapeak ≤30 ngày tuổi, không có thì ước từ ZIK.
/// </summary>
public static class ResearchScoring
{
    public const int HotFrom = 70;
    public const int WarmFrom = 40;
    public static readonly TimeSpan TerapeakFresh = TimeSpan.FromDays(30);

    public static int? KeywordScore(ResearchKeyword k, DateTimeOffset now)
    {
        double demand, sellThrough, competition;
        decimal? price;
        if (k.TerapeakSold is { } sold && k.TerapeakAt is { } at && now - at <= TerapeakFresh)
        {
            // Bán 90 ngày: 100 → 0, 1.000 → 0,4, 10.000 → 0,8, ≥30.000 → 1.
            demand = Scale(Math.Log10(Math.Max(1, sold)), 2, Math.Log10(30_000));
            var st = k.TerapeakSellThroughPercent ?? SellThrough(k.TerapeakSoldListings, k.TerapeakUnsoldListings);
            sellThrough = Clamp((double)(st ?? 0) / 60);
            // Bán mỗi seller trong 90 ngày: ≥5 món/seller là thị trường chưa chia quá mỏng.
            competition = k.TerapeakSellers is > 0 ? Clamp(sold / (double)k.TerapeakSellers.Value / 5) : 0.5;
            price = k.TerapeakAveragePrice ?? k.ZikAveragePrice;
        }
        else if (k.ZikSales is { } zikSales)
        {
            demand = Scale(Math.Log10(Math.Max(1, zikSales)), Math.Log10(50), Math.Log10(5_000));
            sellThrough = k.ZikListingsReturned is > 0 ? Clamp((k.ZikListingsWithSales ?? 0) / (double)k.ZikListingsReturned.Value / 0.7) : 0;
            // Tổng listing đang bán trên eBay: ≤2.000 dễ chen, ≥200.000 bão hòa.
            competition = k.ZikTotalListings is > 0
                ? Clamp((Math.Log10(200_000) - Math.Log10(k.ZikTotalListings.Value)) / (Math.Log10(200_000) - Math.Log10(2_000)))
                : 0.5;
            price = k.ZikAveragePrice;
        }
        else
        {
            return null;
        }

        return Round(40 * demand + 25 * sellThrough + 20 * competition + 15 * PriceFit(price));
    }

    /// <summary>
    /// Điểm sản phẩm: bán 45 · ROI 20 · keyword gốc 20 (thiếu thì chia lại) · giá hợp 15, + thưởng đang lên / ZIK gắn lửa.
    /// ROI luôn tính: chưa rõ nguồn = 50% (trung tính); ZIK đã tìm mà không có hàng Amazon = 0 và trừ thêm 10 — không dropship được thì không thành "nóng".
    /// </summary>
    public static int ProductScore(TrendingItem item, int? keywordScore)
    {
        var parts = new List<(double Weight, double Value)>();
        var sales30 = Sales30(item);
        parts.Add((45, sales30 is null ? 0 : Scale(Math.Log10(Math.Max(1, sales30.Value)), Math.Log10(3), Math.Log10(300))));
        parts.Add((20, item.RoiPercent is { } roi ? Clamp((double)roi / 50)
            : item.SupplierItemId is null && item.SupplierCheckedAt is not null ? 0
            : 0.5));
        if (keywordScore is { } kw) parts.Add((20, Clamp(kw / 100.0)));
        parts.Add((15, PriceFit(item.EbayPrice ?? item.SupplierPrice)));
        var weight = parts.Sum(p => p.Weight);
        var score = parts.Sum(p => p.Weight * p.Value) / weight * 100;
        if (IsRising(item)) score += 5;
        if (item.IsFire) score += 3;
        if (item.SupplierInStock == false) score -= 15; // hàng Amazon đang hết — chưa nên list
        if (item.SupplierItemId is null && item.SupplierCheckedAt is not null) score -= 10; // ZIK tìm không có hàng Amazon — khó dropship
        return Round(score);
    }

    public static int? SellerScore(ResearchSeller s)
    {
        if (s.QuantitySold is not { } sold) return null;
        var demand = Scale(Math.Log10(Math.Max(1, sold)), Math.Log10(30), Math.Log10(3_000));
        var sellThrough = Clamp((double)(s.SellThroughPercent ?? 0) / 80);
        var perListing = s.ActiveListings is > 0 ? Clamp(sold / (double)s.ActiveListings.Value) : 0.5;
        var fit = s.IsAmazonDropship || s.IsWalmartDropship ? 1 : PriceFit(s.AveragePrice);
        return Round(40 * demand + 25 * sellThrough + 20 * perListing + 15 * fit);
    }

    public static ResearchHeat Heat(int? score) => score switch
    {
        null => ResearchHeat.New,
        >= HotFrom => ResearchHeat.Hot,
        >= WarmFrom => ResearchHeat.Warm,
        _ => ResearchHeat.Cold
    };

    public static TimeSpan KeywordRescanAfter(ResearchHeat heat) => heat switch
    {
        ResearchHeat.Hot => TimeSpan.FromDays(2),
        ResearchHeat.Warm => TimeSpan.FromDays(7),
        _ => TimeSpan.FromDays(21)
    };

    public static TimeSpan SellerRescanAfter(ResearchHeat heat) =>
        heat == ResearchHeat.Hot ? TimeSpan.FromDays(3) : TimeSpan.FromDays(10);

    /// <summary>Đang lên: bán tăng ≥30% so lần trước (nền đủ lớn), hoặc nhịp 7 ngày nhanh hơn nhịp 30 ngày ≥30%.</summary>
    public static bool IsRising(TrendingItem item)
    {
        if (item.Sales is { } now && item.PreviousSales is { } before && before >= 5 && now >= before * 1.3) return true;
        return item.Sales7d is { } week && item.SalesWindowDays == 30 && item.Sales is { } month && month >= 10 && week * 30.0 / 7 >= month * 1.3;
    }

    public static bool IsRising(ResearchKeyword k) =>
        (k.TerapeakSold is { } sold && k.TerapeakPreviousSold is { } prevSold && prevSold >= 100 && sold >= prevSold * 1.3)
        || (k.ZikSales is { } sales && k.ZikPreviousSales is { } prev && prev >= 50 && sales >= prev * 1.3);

    public static decimal? SellThrough(int? sold, int? unsold) =>
        sold is { } s && unsold is { } u && s + u > 0 ? Math.Round(s * 100m / (s + u), 2) : null;

    /// <summary>Quy về số bán ~30 ngày khi biết cửa sổ; Category Research không nói cửa sổ → dùng nguyên số.</summary>
    private static double? Sales30(TrendingItem item) => item.Sales switch
    {
        null => null,
        var s when item.SalesWindowDays is > 0 and not 30 => s.Value * 30.0 / item.SalesWindowDays.Value,
        var s => s.Value
    };

    /// <summary>Giá bán eBay $15–60 dễ dropship (đủ lãi sau phí, ít hoàn); giảm dần tới $5 và $150.</summary>
    private static double PriceFit(decimal? price) => price switch
    {
        null => 0.5,
        < 15 => Clamp(((double)price.Value - 5) / 10),
        <= 60 => 1,
        _ => Clamp((150 - (double)price.Value) / 90)
    };

    private static double Scale(double value, double from, double to) => Clamp((value - from) / (to - from));

    private static double Clamp(double value) => double.IsNaN(value) ? 0 : Math.Clamp(value, 0, 1);

    private static int Round(double value) => (int)Math.Round(Math.Clamp(value, 0, 100), MidpointRounding.AwayFromZero);
}

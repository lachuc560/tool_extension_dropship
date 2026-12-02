using EbayManager.Api.Entities;
using EbayManager.Api.Features.Trending.Research;

namespace EbayManager.Api.Tests;

/// <summary>Trending phần 2: chuẩn hóa keyword, tách cụm từ, điểm "nên bán" (số thật 2026-10-11 làm mốc).</summary>
public class ResearchScoringTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 11, 8, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("  Insulated   TUMBLER 40oz!! ", "insulated tumbler 40oz")]
    [InlineData("Cat Tree / Tower, Condo", "cat tree tower condo")]
    [InlineData("kid's 2-in-1 bike", "kid's 2-in-1 bike")]
    [InlineData("12345", null)]
    [InlineData("a", null)]
    [InlineData("one two three four five six seven eight nine ten eleven", null)]
    public void Normalize_keeps_meaningful_text_only(string raw, string? expected)
    {
        Assert.Equal(expected, KeywordText.Normalize(raw));
    }

    [Fact]
    public void Phrases_skip_stop_words_numbers_and_repeats_at_the_edges()
    {
        var phrases = KeywordText.Phrases("HAUSHOF 24oz Stainless Steel Travel Mug Double Wall Vacuum Insulated Tumbler Cup").ToList();

        Assert.Contains("stainless steel", phrases);
        Assert.Contains("insulated tumbler cup", phrases);
        Assert.Contains("travel mug", phrases);
        Assert.DoesNotContain(phrases, p => p.StartsWith("for ") || p.EndsWith(" new"));
        Assert.Equal("cat tree tower condo", KeywordText.ShortKeyword("Cat Tree Tower Condo for Large Cats Black New"));
        Assert.Null(KeywordText.ShortKeyword("New Set 2 Pack"));
    }

    [Fact]
    public void Keyword_score_prefers_fresh_terapeak_and_penalises_saturated_markets()
    {
        // "insulated tumbler" 2026-10-11: Terapeak 38.042 bán / 16.729 seller / sell-through ~22% / $31,72 → thị trường to nhưng đông.
        var tumbler = new ResearchKeyword
        {
            TerapeakAt = Now.AddDays(-1), TerapeakSold = 38042, TerapeakSellers = 16729, TerapeakSellThroughPercent = 22.37m, TerapeakAveragePrice = 31.72m,
            ZikSales = 1516, ZikListingsWithSales = 58, ZikListingsReturned = 73, ZikTotalListings = 115414, ZikAveragePrice = 23.87m
        };
        // "packing cubes": 27.613 bán / 4.441 seller → mỗi seller bán nhiều hơn.
        var cubes = new ResearchKeyword { TerapeakAt = Now.AddDays(-1), TerapeakSold = 27613, TerapeakSellers = 4441, TerapeakSoldListings = 6133, TerapeakUnsoldListings = 41134, TerapeakAveragePrice = 24.85m };

        var tumblerScore = ResearchScoring.KeywordScore(tumbler, Now)!.Value;
        var cubesScore = ResearchScoring.KeywordScore(cubes, Now)!.Value;
        Assert.InRange(tumblerScore, 65, 80);
        Assert.True(cubesScore > tumblerScore - 10);

        // Số Terapeak cũ hơn 30 ngày → quay về ước lượng từ ZIK.
        tumbler.TerapeakAt = Now.AddDays(-40);
        var zikOnly = ResearchScoring.KeywordScore(tumbler, Now)!.Value;
        Assert.InRange(zikOnly, 60, 80);
        Assert.Null(ResearchScoring.KeywordScore(new ResearchKeyword(), Now));
    }

    [Fact]
    public void Agent_guide_carries_the_verbatim_terapeak_query()
    {
        // eBay chỉ nhận đúng văn bản truy vấn của trang Seller Hub (sửa một ký tự → 502, đã thử 2026-10-11).
        using var fixture = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Terapeak", "unified-search.json")));
        Assert.Equal(fixture.RootElement.GetProperty("request").GetProperty("query").GetString(), EbayManager.Api.Features.Trending.Agent.AgentGuide.TerapeakQuery);
        Assert.Contains(System.Text.Json.JsonSerializer.Serialize(EbayManager.Api.Features.Trending.Agent.AgentGuide.TerapeakQuery), EbayManager.Api.Features.Trending.Agent.AgentGuide.Build("https://manusops.com"));
    }

    [Fact]
    public void Heat_and_rescan_follow_score()
    {
        Assert.Equal(ResearchHeat.Hot, ResearchScoring.Heat(70));
        Assert.Equal(ResearchHeat.Warm, ResearchScoring.Heat(40));
        Assert.Equal(ResearchHeat.Cold, ResearchScoring.Heat(39));
        Assert.Equal(ResearchHeat.New, ResearchScoring.Heat(null));
        Assert.Equal(TimeSpan.FromDays(2), ResearchScoring.KeywordRescanAfter(ResearchHeat.Hot));
        Assert.Equal(TimeSpan.FromDays(21), ResearchScoring.KeywordRescanAfter(ResearchHeat.Cold));
    }

    [Fact]
    public void Product_score_rewards_sales_roi_and_rising()
    {
        var steady = new TrendingItem { Sales = 120, SalesWindowDays = 30, EbayPrice = 29.99m, RoiPercent = 40m };
        var weak = new TrendingItem { Sales = 4, EbayPrice = 4.99m };
        var rising = new TrendingItem { Sales = 120, SalesWindowDays = 30, EbayPrice = 29.99m, RoiPercent = 40m, Sales7d = 45 };

        var steadyScore = ResearchScoring.ProductScore(steady, 70);
        Assert.InRange(steadyScore, 70, 95);
        Assert.True(ResearchScoring.ProductScore(weak, null) < 30);
        Assert.True(ResearchScoring.IsRising(rising));
        Assert.False(ResearchScoring.IsRising(steady));
        Assert.Equal(steadyScore + 5, ResearchScoring.ProductScore(rising, 70));
        Assert.True(ResearchScoring.IsRising(new TrendingItem { Sales = 13, PreviousSales = 10 }));
        Assert.False(ResearchScoring.IsRising(new TrendingItem { Sales = 6, PreviousSales = 4 })); // nền quá nhỏ
    }

    [Fact]
    public void Product_without_an_amazon_source_never_tops_one_that_can_be_dropshipped()
    {
        // Bán rất chạy, giá hợp: có nguồn Amazon lãi tốt > chưa rõ nguồn > ZIK đã tìm mà không có hàng Amazon.
        var sourced = new TrendingItem { Sales = 900, SalesWindowDays = 30, EbayPrice = 29.99m, SupplierItemId = "B0SOURCED1", RoiPercent = 60m };
        var unknown = new TrendingItem { Sales = 900, SalesWindowDays = 30, EbayPrice = 29.99m };
        var noAmazon = new TrendingItem { Sales = 900, SalesWindowDays = 30, EbayPrice = 29.99m, SupplierCheckedAt = DateTimeOffset.UtcNow };

        var (a, b, c) = (ResearchScoring.ProductScore(sourced, null), ResearchScoring.ProductScore(unknown, null), ResearchScoring.ProductScore(noAmazon, null));
        Assert.True(a > b && b > c, $"{a} > {b} > {c}");
        Assert.True(b < 100);
        Assert.True(c < ResearchScoring.HotFrom);
    }
}

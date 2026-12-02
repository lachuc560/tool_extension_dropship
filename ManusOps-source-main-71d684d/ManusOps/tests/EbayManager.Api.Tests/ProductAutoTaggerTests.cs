using System.Text.Json;
using EbayManager.Api.Features.Products;

namespace EbayManager.Api.Tests;

public class ProductAutoTaggerTests
{
    [Fact]
    public void Builds_category_brand_and_currency_warning_for_non_usd_crawl()
    {
        var tags = ProductAutoTagger.Build(
            categoryName: "Webcams",
            categoryPath: "Computers/Tablets & Networking > Laptop & Desktop Accessories > Webcams",
            breadcrumb: ["Electronics", "Computers & Accessories", "Webcams"],
            brand: "Logitech",
            aspects: new Dictionary<string, string> { ["Brand"] = "Logitech" },
            currency: "VND");

        Assert.Equal(["Webcams", "Logitech", "VND-Check"], tags);
    }

    [Fact]
    public void Omits_currency_tag_for_usd_and_cleans_amazon_byline_brand()
    {
        var tags = ProductAutoTagger.Build(
            categoryName: "Webcams",
            brand: "Visit the Logitech Store",
            currency: "USD");

        Assert.Equal(["Webcams", "Logitech"], tags);
    }

    [Fact]
    public void Falls_back_to_breadcrumb_and_skips_generic_labels()
    {
        var tags = ProductAutoTagger.Build(
            categoryName: "Other",
            breadcrumb: ["Home", "Electronics", "Headphones", "Other"],
            brand: "Unbranded",
            aspects: new Dictionary<string, string>
            {
                ["Brand"] = "Brand: Sony",
            },
            currency: "USD");

        Assert.Equal(["Headphones", "Sony"], tags);
    }

    [Fact]
    public void Returns_empty_when_only_generic_or_missing_metadata()
    {
        var tags = ProductAutoTagger.Build(
            categoryName: "N/A",
            brand: "Generic",
            aspects: new Dictionary<string, string>
            {
                ["Brand"] = "Does Not Apply",
                ["Type"] = "Other",
            },
            currency: "USD");

        Assert.Empty(tags);
    }

    [Fact]
    public void Deduplicates_case_insensitively_and_handles_overlong_category_without_throwing()
    {
        var tags = ProductAutoTagger.Build(
            categoryName: "Smart Home Security Cameras, Indoor and Outdoor Wireless Kits",
            brand: "Smart Home Security Cameras",
            currency: "USD");

        Assert.Equal(["Smart Home Security Cameras"], tags);
    }

    [Fact]
    public void Extracts_breadcrumb_array_and_string_from_raw_json()
    {
        using var arrDoc = JsonDocument.Parse("""{"breadcrumb":["Electronics","Webcams"]}""");
        Assert.Equal(["Electronics", "Webcams"], ProductAutoTagger.ExtractBreadcrumbFromRaw(arrDoc.RootElement));

        using var strDoc = JsonDocument.Parse("""{"breadcrumbs":"Electronics > Audio > Headphones"}""");
        Assert.Equal(["Electronics", "Audio", "Headphones"], ProductAutoTagger.ExtractBreadcrumbFromRaw(strDoc.RootElement));
    }
}

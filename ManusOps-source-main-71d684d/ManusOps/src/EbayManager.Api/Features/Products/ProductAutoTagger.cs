using System.Text.Json;
using System.Text.RegularExpressions;

namespace EbayManager.Api.Features.Products;

/// <summary>
/// Tự sinh bộ tag gọn (tối đa 3 tag) chỉ từ dữ liệu thật vừa crawl:
/// 1) Danh mục / loại hàng (từ eBay category đã tra, breadcrumb nguồn, hoặc aspect loại hàng)
/// 2) Thương hiệu thật (bỏ các nhãn chung chung như Generic / Unbranded / N/A)
/// 3) Cảnh báo tiền tệ khác USD (ví dụ VND-Check) để người bán dễ lọc sản phẩm cần đổi giá.
/// Không bao giờ bịa tag khi dữ liệu không có.
/// </summary>
public static partial class ProductAutoTagger
{
    private const int MaxTagLength = 40;

    private static readonly HashSet<string> GenericCategories = new(StringComparer.OrdinalIgnoreCase)
    {
        "other", "all", "home", "all departments", "shop all", "general",
        "miscellaneous", "misc", "unknown", "n/a", "na", "none",
        "does not apply", "not specified", "uncategorized", "products", "items"
    };

    private static readonly HashSet<string> GenericBrands = new(StringComparer.OrdinalIgnoreCase)
    {
        "generic", "unbranded", "unbranded/generic", "unknown", "does not apply",
        "n/a", "na", "none", "not specified", "no brand", "other", "oem",
        "non-branded", "brandless", "private label", "-", "—"
    };

    private static readonly string[] CategoryAspectKeys =
    [
        "Product Type", "Item Type Name", "Item Type", "Category", "Type", "Sub-Type"
    ];

    private static readonly string[] BrandAspectKeys =
    [
        "Brand", "Brand Name", "Manufacturer"
    ];

    public static List<string> Build(
        string? categoryName = null,
        string? categoryPath = null,
        IEnumerable<string>? breadcrumb = null,
        string? brand = null,
        IReadOnlyDictionary<string, string>? aspects = null,
        string? currency = null)
    {
        var candidates = new List<string>(3);

        var resolvedCategory = ResolveCategoryTag(categoryName, categoryPath, breadcrumb, aspects);
        if (resolvedCategory is not null)
        {
            candidates.Add(resolvedCategory);
        }

        var resolvedBrand = ResolveBrandTag(brand, aspects);
        if (resolvedBrand is not null)
        {
            candidates.Add(resolvedBrand);
        }

        var resolvedCurrency = ResolveCurrencyWarningTag(currency);
        if (resolvedCurrency is not null)
        {
            candidates.Add(resolvedCurrency);
        }

        return ProductService.NormalizeTags(candidates);
    }

    public static List<string> ExtractBreadcrumbFromRaw(JsonElement? raw)
    {
        var list = new List<string>();
        if (raw is null || raw.Value.ValueKind != JsonValueKind.Object) return list;
        if (!raw.Value.TryGetProperty("breadcrumb", out var prop) && !raw.Value.TryGetProperty("breadcrumbs", out prop))
            return list;

        if (prop.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in prop.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String)
                {
                    var text = Collapse(item.GetString());
                    if (text.Length > 0) list.Add(text);
                }
            }
        }
        else if (prop.ValueKind == JsonValueKind.String)
        {
            var rawText = prop.GetString();
            if (!string.IsNullOrWhiteSpace(rawText))
            {
                foreach (var part in rawText.Split(['>', '›', '»'], StringSplitOptions.RemoveEmptyEntries))
                {
                    var text = Collapse(part);
                    if (text.Length > 0) list.Add(text);
                }
            }
        }

        return list;
    }

    public static string? ExtractStringFromRaw(JsonElement? raw, params string[] keys)
    {
        if (raw is null || raw.Value.ValueKind != JsonValueKind.Object) return null;
        foreach (var key in keys)
        {
            if (raw.Value.TryGetProperty(key, out var prop) && prop.ValueKind == JsonValueKind.String)
            {
                var val = Collapse(prop.GetString());
                if (val.Length > 0) return val;
            }
        }

        return null;
    }

    private static string? ResolveCategoryTag(
        string? categoryName,
        string? categoryPath,
        IEnumerable<string>? breadcrumb,
        IReadOnlyDictionary<string, string>? aspects)
    {
        var direct = CleanCategoryCandidate(categoryName);
        if (direct is not null) return direct;

        if (!string.IsNullOrWhiteSpace(categoryPath))
        {
            var segments = categoryPath.Split(['>', '›', '»'], StringSplitOptions.RemoveEmptyEntries);
            for (var i = segments.Length - 1; i >= 0; i--)
            {
                var seg = CleanCategoryCandidate(segments[i]);
                if (seg is not null) return seg;
            }
        }

        if (breadcrumb is not null)
        {
            var crumbs = breadcrumb.ToList();
            for (var i = crumbs.Count - 1; i >= 0; i--)
            {
                var seg = CleanCategoryCandidate(crumbs[i]);
                if (seg is not null) return seg;
            }
        }

        if (aspects is not null)
        {
            foreach (var key in CategoryAspectKeys)
            {
                if (TryGetAspect(aspects, key, out var rawVal))
                {
                    var seg = CleanCategoryCandidate(rawVal);
                    if (seg is not null) return seg;
                }
            }
        }

        return null;
    }

    private static string? ResolveBrandTag(string? brand, IReadOnlyDictionary<string, string>? aspects)
    {
        var direct = CleanBrandCandidate(brand);
        if (direct is not null) return direct;

        if (aspects is not null)
        {
            foreach (var key in BrandAspectKeys)
            {
                if (TryGetAspect(aspects, key, out var rawVal))
                {
                    var cleaned = CleanBrandCandidate(rawVal);
                    if (cleaned is not null) return cleaned;
                }
            }
        }

        return null;
    }

    private static string? ResolveCurrencyWarningTag(string? currency)
    {
        var code = (currency ?? string.Empty).Trim().ToUpperInvariant();
        if (code.Length != 3 || code == "USD" || !code.All(char.IsAsciiLetter))
        {
            return null;
        }

        return $"{code}-Check";
    }

    public static bool IsCurrencyWarningTag(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag) || tag.Length != 9) return false;
        return tag.EndsWith("-Check", StringComparison.OrdinalIgnoreCase)
            && char.IsAsciiLetter(tag[0])
            && char.IsAsciiLetter(tag[1])
            && char.IsAsciiLetter(tag[2]);
    }

    private static string? CleanCategoryCandidate(string? raw)
    {
        var value = Collapse(raw);
        if (value.Length < 2) return null;

        if (value.Length > MaxTagLength)
        {
            var comma = value.IndexOf(',');
            if (comma is >= 2 and <= MaxTagLength)
            {
                value = value[..comma].Trim();
            }
            else
            {
                return null;
            }
        }

        if (value.Length is < 2 or > MaxTagLength) return null;
        if (GenericCategories.Contains(value)) return null;
        if (!value.Any(char.IsLetter)) return null;
        if (LooksLikeUrl(value)) return null;
        return value;
    }

    private static string? CleanBrandCandidate(string? raw)
    {
        var value = Collapse(raw);
        if (value.Length == 0) return null;

        value = VisitStoreRegex().Replace(value, "$1");
        value = BrandPrefixRegex().Replace(value, string.Empty);
        value = Collapse(value);

        if (value.Length is < 2 or > MaxTagLength) return null;
        if (GenericBrands.Contains(value)) return null;
        if (!value.Any(char.IsLetter)) return null;
        if (LooksLikeUrl(value)) return null;
        return value;
    }

    private static bool TryGetAspect(IReadOnlyDictionary<string, string> aspects, string key, out string value)
    {
        if (aspects.TryGetValue(key, out var found) && !string.IsNullOrWhiteSpace(found))
        {
            value = found;
            return true;
        }

        foreach (var pair in aspects)
        {
            if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(pair.Value))
            {
                value = pair.Value;
                return true;
            }
        }

        value = string.Empty;
        return false;
    }

    private static bool LooksLikeUrl(string value) =>
        value.Contains("http://", StringComparison.OrdinalIgnoreCase)
        || value.Contains("https://", StringComparison.OrdinalIgnoreCase)
        || value.Contains("www.", StringComparison.OrdinalIgnoreCase);

    private static string Collapse(string? raw) =>
        WhitespaceRegex().Replace(raw ?? string.Empty, " ").Trim();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    [GeneratedRegex(@"^visit\s+the\s+(.+?)\s+store$", RegexOptions.IgnoreCase)]
    private static partial Regex VisitStoreRegex();

    [GeneratedRegex(@"^brand\s*:\s*", RegexOptions.IgnoreCase)]
    private static partial Regex BrandPrefixRegex();
}

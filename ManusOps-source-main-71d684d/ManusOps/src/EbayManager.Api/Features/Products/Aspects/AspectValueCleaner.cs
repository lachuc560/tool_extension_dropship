using System.Text.RegularExpressions;
using EbayManager.Api.Integrations.Ebay;

namespace EbayManager.Api.Features.Products.Aspects;

public record CleanedAspectValue(string? Value, string? Reason = null, string? Warning = null);

public static class AspectValueCleaner
{
    private static readonly HashSet<string> Noise = new(StringComparer.OrdinalIgnoreCase)
        { "", "0", "0.0", "N", "No", "None", "N/A", "NA", "Does not apply", "Unknown" };

    public static string CollapseWhitespace(string value) => Regex.Replace(value, @"\s+", " ").Trim();

    public static bool IsGarbage(string value)
    {
        var clean = CollapseWhitespace(value);
        // Số 0 kèm đơn vị là placeholder của catalog nguồn, không phải thông số có ích để điền eBay.
        return Noise.Contains(clean) || Regex.IsMatch(clean, @"^0+(?:[.,]0+)?(?:\s*[\p{L}]+)?$", RegexOptions.IgnoreCase);
    }

    public static CleanedAspectValue Clean(string value, CategoryAspect? aspect = null)
    {
        value = CollapseWhitespace(value);
        if (IsGarbage(value)) return new(null, "Giá trị rỗng hoặc placeholder của nguồn");
        if (aspect is null) return new(value);
        var name = AspectNameNormalizer.Normalize(aspect.Name);
        if (name == "publicationyear")
        {
            var years = Regex.Matches(value, @"(?<!\d)[12]\d{3}(?!\d)").Select(m => m.Value).Distinct().ToArray();
            // Nhiều năm trong một chuỗi là mơ hồ; không tự chọn năm xuất bản.
            if (years.Length != 1) return new(null, "Không xác định được một năm xuất bản từ nguồn");
            value = years[0];
        }
        if (name == "format")
            value = Regex.Replace(value, @"\s", "").ToLowerInvariant() switch
            {
                "hardcover" or "hardback" => "Hardcover",
                "paperback" or "softcover" => "Paperback",
                _ => value
            };
        if (aspect.Mode.Equals("SELECTION_ONLY", StringComparison.OrdinalIgnoreCase))
        {
            var canonical = aspect.Values.FirstOrDefault(v => SelectionKey(v) == SelectionKey(value));
            if (canonical is null) return new(null, "Giá trị không nằm trong danh sách eBay");
            value = canonical;
        }
        if (aspect.MaxLength is > 0 && value.Length > aspect.MaxLength.Value)
        {
            // Không cắt mã định danh hoặc giá trị chọn sẵn vì sẽ biến chúng thành giá trị không hợp lệ.
            if (name is "isbn" or "upc" or "ean" or "mpn" || aspect.Mode.Equals("SELECTION_ONLY", StringComparison.OrdinalIgnoreCase))
                return new(null, "Giá trị vượt độ dài tối đa của eBay");
            var limit = aspect.MaxLength.Value;
            if (char.IsHighSurrogate(value[limit - 1])) limit--;
            return new(value[..limit].TrimEnd(), Warning: $"{aspect.Name}: đã cắt giá trị nguồn về tối đa {aspect.MaxLength} ký tự; hãy kiểm tra trước khi lưu.");
        }
        return new(value);
    }

    internal static string SelectionKey(string value) => Regex.Replace(value, @"\s", "").ToUpperInvariant();
}

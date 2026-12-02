using System.Text.RegularExpressions;
using EbayManager.Api.Common.Errors;

namespace EbayManager.Api.Common.Text;

/// <summary>Chỉ luồng biến thể được miễn nhận nhầm điện thoại cho mã/kích thước có bằng chứng trong sản phẩm.</summary>
public sealed class ListingVariantTextGuard
{
    private static readonly Regex Identifier = new(@"\b(?<label>UPC|EAN|GTIN|ISBN|MPN|Model(?:\s+(?:number|no\.?))?)\s*[:=#]?\s*(?<value>\d{8,20}|[A-Z][A-Z0-9]{3,31})\b", RegexOptions.IgnoreCase);
    private static readonly Regex Measurement = new(@"(?<![\p{L}\p{N}])(?<value>\d+(?:[.,]\d+)?(?:(?:\s*(?:x|×|by)\s*|\s+)\d+(?:[.,]\d+)?){0,5})\s*(?<unit>mm|cm|m|inches|inch|in|ft|feet|kg|g|lbs|lb|oz|ml|l)\b", RegexOptions.IgnoreCase);
    private static readonly Regex ContactCue = new(@"\b(?:phone|telephone|tel|mobile|call|contact|whatsapp|telegram|wechat|email|e-mail|instagram|facebook|tiktok|zalo)\b|\btext\s+(?:me|us|at)\b|liên hệ|điện thoại", RegexOptions.IgnoreCase);
    // Đồng bộ với nhận diện rộng của guard chung, nhưng không âm thầm xoá chuỗi số chưa phân loại được.
    private static readonly Regex ContactAddress = new(@"https?://|www\.|@", RegexOptions.IgnoreCase);
    private static readonly Regex UnclassifiedNumber = new(@"(\+?\d[\d\-\s().]{7,}\d)");
    private readonly HashSet<string> _facts = new(StringComparer.OrdinalIgnoreCase);

    public ListingVariantTextGuard(string title, string? description, IEnumerable<string> aspectHints)
    {
        foreach (var source in new[] { title, description ?? "" }.Concat(aspectHints))
        {
            // Có dấu hiệu liên hệ thì nhãn Model/UPC không đủ để chứng minh đây là dữ kiện sản phẩm.
            if (ContactCue.IsMatch(source) || ContactAddress.IsMatch(source)) continue;
            foreach (var fact in FactSpans(source)) _facts.Add(fact.Key);
        }
    }

    public IReadOnlyList<string> Violations(string? text) => MarketplaceTextGuard.Violations(Mask(text ?? "").Text);

    public string Sanitize(string? text)
    {
        var masked = Mask(text ?? "");
        if (UnclassifiedNumber.IsMatch(masked.Text))
            throw new AppException(502, "Có chuỗi số chưa xác định được là mã/kích thước sản phẩm hay thông tin liên hệ. Hãy kiểm tra và nhập tay.", "ai_invalid_response");
        var clean = MarketplaceTextGuard.Sanitize(masked.Text).Replace("[removed]", "").Trim();
        if (MarketplaceTextGuard.Violations(clean).Count > 0)
            throw new AppException(502, "Nội dung đề xuất có thông tin liên hệ ngoài eBay. Hãy kiểm tra và nhập tay.", "ai_invalid_response");
        foreach (var (marker, original) in masked.Values) clean = clean.Replace(marker, original, StringComparison.Ordinal);
        return clean;
    }

    private (string Text, List<(string Marker, string Original)> Values) Mask(string text)
    {
        var values = new List<(string Marker, string Original)>();
        // Không che phần local-part/path: marker có thể làm regex email/URL mất dấu địa chỉ.
        if (ContactCue.IsMatch(text) || ContactAddress.IsMatch(text)) return (text, values);
        var spans = FactSpans(text).Where(f => _facts.Contains(f.Key)).OrderByDescending(f => f.Index).ToList();
        var right = text.Length;
        foreach (var span in spans)
        {
            if (span.Index + span.Length > right) continue;
            var original = text.Substring(span.Index, span.Length);
            var marker = "\uE000FACT" + new string((char)('A' + values.Count % 26), values.Count / 26 + 1) + "\uE001";
            while (text.Contains(marker, StringComparison.Ordinal)) marker += "Q";
            values.Add((marker, original));
            text = text.Remove(span.Index, span.Length).Insert(span.Index, marker);
            right = span.Index;
        }
        return (text, values);
    }

    private static IEnumerable<(int Index, int Length, string Key)> FactSpans(string text)
    {
        foreach (Match match in Identifier.Matches(text))
        {
            var value = match.Groups["value"];
            var label = match.Groups["label"].Value.StartsWith("Model", StringComparison.OrdinalIgnoreCase) ? "Model" : match.Groups["label"].Value;
            yield return (value.Index, value.Length, "id:" + label + ":" + value.Value);
        }
        foreach (Match match in Measurement.Matches(text))
        {
            var value = match.Groups["value"];
            yield return (value.Index, value.Length, "measure:" + Regex.Replace(value.Value, @"\s+", " ") + ":" + match.Groups["unit"].Value);
        }
    }
}

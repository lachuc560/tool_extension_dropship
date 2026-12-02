using System.Text.RegularExpressions;

namespace EbayManager.Api.Common.Text;

public static class MarketplaceTextGuard
{
    private static readonly Regex Email = new(@"[A-Z0-9._%+\-]+@[A-Z0-9.\-]+\.[A-Z]{2,}", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Phone = new(@"(\+?\d[\d\-\s().]{7,}\d)", RegexOptions.Compiled);
    private static readonly Regex Url = new(@"https?://[^\s]+|www\.[^\s]+", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Social = new(@"\b(whatsapp|telegram|wechat|instagram|facebook|tiktok)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static IReadOnlyList<string> Violations(string? text)
    {
        var value = text ?? string.Empty;
        var issues = new List<string>();
        if (Email.IsMatch(value)) issues.Add("Mô tả không được chứa email.");
        if (Phone.IsMatch(value)) issues.Add("Mô tả không được chứa số điện thoại.");
        if (Url.IsMatch(value)) issues.Add("Mô tả không được chứa URL ngoài eBay.");
        if (Social.IsMatch(value)) issues.Add("Mô tả không được chứa kênh liên hệ ngoài eBay.");
        return issues;
    }

    public static string Sanitize(string? text)
    {
        var value = text ?? string.Empty;
        value = Email.Replace(value, "[removed]");
        value = Url.Replace(value, "[removed]");
        value = Phone.Replace(value, "[removed]");
        return value.Trim();
    }
}

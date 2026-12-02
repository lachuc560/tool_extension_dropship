using System.Text.RegularExpressions;

namespace EbayManager.Api.Common.Text;

/// <summary>
/// Bóc email/tin nhắn HTML của eBay thành chữ đọc được — thư hệ thống eBay gửi
/// nguyên trang email HTML (DOCTYPE + style + font MarketSans…), hiển thị thô là rác.
/// Chỉ dùng lúc HIỂN THỊ (DTO/AI prompt) — DB vẫn giữ body gốc làm nguồn sự thật.
/// </summary>
public static partial class HtmlText
{
    [GeneratedRegex(@"<(script|style|head)[^>]*>.*?</\1\s*>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex BlockTags();

    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex Comments();

    [GeneratedRegex(@"<br\s*/?>|</p\s*>|</div\s*>|</tr\s*>|</li\s*>|</h[1-6]\s*>|</table\s*>", RegexOptions.IgnoreCase)]
    private static partial Regex LineBreakTags();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex AnyTag();

    [GeneratedRegex(@"[ \t\u00A0\u200B]+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"\s*\n\s*")]
    private static partial Regex AroundNewlines();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex ManyNewlines();

    /// <summary>Tin nhắn là email HTML của hệ thống eBay (không phải chat thường) — tín hiệu: cả trang HTML.</summary>
    public static bool IsHtmlEmail(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return false;
        }

        return body.Contains("<html", StringComparison.OrdinalIgnoreCase)
            || body.TrimStart().StartsWith("<!DOCTYPE", StringComparison.OrdinalIgnoreCase);
    }

    public static string ToPlainText(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return string.Empty;
        }

        // Tin thường (không phải HTML) trả nguyên văn
        if (!body.Contains('<'))
        {
            return body.Trim();
        }

        var text = BlockTags().Replace(body, " ");
        text = Comments().Replace(text, " ");
        text = LineBreakTags().Replace(text, "\n");
        text = AnyTag().Replace(text, " ");
        text = System.Net.WebUtility.HtmlDecode(text);
        text = Spaces().Replace(text, " ");
        text = AroundNewlines().Replace(text, "\n");
        text = ManyNewlines().Replace(text, "\n\n");
        return text.Trim();
    }
}

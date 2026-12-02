using System.Text;

namespace EbayManager.Api.Features.Trending.Research;

/// <summary>Chuẩn hóa keyword và tách cụm từ (2–4 từ) từ tên sản phẩm / listing để nạp kho keyword.</summary>
public static class KeywordText
{
    public const int MaxLength = 120;

    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
    {
        "a", "an", "and", "the", "for", "with", "of", "to", "in", "on", "by", "at", "from", "or", "is", "it", "its", "as",
        "your", "you", "my", "our", "his", "her", "this", "that", "these", "all", "any", "per", "via", "w", "x",
        "new", "brand", "nwt", "nib", "free", "fast", "shipping", "ship", "ships", "sale", "hot", "best", "top", "quality",
        "high", "premium", "great", "genuine", "authentic", "original", "official", "usa", "us", "lot", "lots", "bulk",
        "pcs", "pc", "piece", "pieces", "pack", "packs", "set", "sets", "count", "ct", "size", "sizes", "color", "colors",
        "oz", "inch", "inches", "in.", "cm", "mm", "lb", "lbs", "ft", "ml", "l", "kg", "g", "qty", "item", "items",
        "black", "white", "red", "blue", "green", "pink", "gray", "grey", "brown", "silver", "gold", "beige", "purple",
        "s", "m", "xl", "xxl", "large", "small", "medium", "mini", "big", "plus", "pro", "max", "ultra", "edition", "limited",
        "gift", "gifts", "women", "men", "womens", "mens", "kids", "adult", "adults", "unisex", "boys", "girls"
    };

    /// <summary>Chữ thường, bỏ ký tự lạ, gộp khoảng trắng. Trả null nếu không thành keyword hợp lệ (2–120 ký tự, có chữ, ≤10 từ).</summary>
    public static string? Normalize(string? raw)
    {
        var text = Clean(raw);
        if (text is null || text.Length is < 2 or > MaxLength || !text.Any(char.IsLetter)) return null;
        return text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length > 10 ? null : text;
    }

    /// <summary>Chữ thường, bỏ ký tự lạ, gộp khoảng trắng — chưa kiểm độ dài (dùng cho tên listing dài).</summary>
    private static string? Clean(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var builder = new StringBuilder(raw.Length);
        var lastSpace = true;
        foreach (var ch in raw.Trim().ToLowerInvariant())
        {
            var keep = char.IsLetterOrDigit(ch) || ch is '&' or '\'' or '-' || ch == '.';
            if (keep)
            {
                builder.Append(ch);
                lastSpace = false;
            }
            else if (!lastSpace)
            {
                builder.Append(' ');
                lastSpace = true;
            }
        }

        var text = builder.ToString().Trim(' ', '-', '\'', '.', '&');
        return text.Length == 0 ? null : text;
    }

    public static string[] Words(string text) =>
        (Clean(text) ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => w.Trim('-', '\'', '.', '&')).Where(w => w.Length > 0).ToArray();

    /// <summary>Cụm 2–<paramref name="maxWords"/> từ có nghĩa trong một tên: không đầu/cuối bằng stop-word hoặc số, không trùng từ.</summary>
    public static IEnumerable<string> Phrases(string title, int minWords = 2, int maxWords = 4)
    {
        var words = Words(title);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var size = minWords; size <= maxWords; size++)
        {
            for (var start = 0; start + size <= words.Length; start++)
            {
                var slice = words.AsSpan(start, size).ToArray();
                if (!Meaningful(slice[0]) || !Meaningful(slice[^1])) continue;
                if (slice.Distinct(StringComparer.Ordinal).Count() != slice.Length) continue;
                if (slice.Count(Meaningful) < Math.Min(2, size)) continue;
                var phrase = string.Join(' ', slice);
                if (phrase.Length <= MaxLength && seen.Add(phrase)) yield return phrase;
            }
        }
    }

    /// <summary>Keyword ngắn từ tên listing (4 từ có nghĩa đầu tiên) — dùng cho listing bán chạy tuần / của seller.</summary>
    public static string? ShortKeyword(string? title, int words = 4)
    {
        if (title is null) return null;
        var kept = Words(title).Where(Meaningful).Take(words).ToArray();
        return kept.Length >= 2 ? Normalize(string.Join(' ', kept)) : null;
    }

    public static bool Meaningful(string word) =>
        word.Length >= 2 && !StopWords.Contains(word) && word.Any(char.IsLetter) && !word.All(c => char.IsDigit(c) || c is '.' or '-');
}

using System.Net;
using System.Text.RegularExpressions;
using EbayManager.Api.Common.Text;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.AiStudio;

/// <summary>
/// Lọc liên hệ ngoài eBay cho AI Studio: email, link, mạng xã hội, số điện thoại DẠNG ĐIỆN THOẠI (xxx-xxx-xxxx, +84…).
/// Không dùng bộ lọc số điện thoại chung vì nó xóa nhầm năm / dải model ("2019-2024", "iPhone 15 14 13 12", MPN dài).
/// </summary>
public static partial class AiContactGuard
{
    [GeneratedRegex(@"[A-Z0-9._%+\-]+@[A-Z0-9.\-]+\.[A-Z]{2,}", RegexOptions.IgnoreCase)]
    private static partial Regex Email();

    [GeneratedRegex(@"https?://\S+|www\.\S+", RegexOptions.IgnoreCase)]
    private static partial Regex Url();

    [GeneratedRegex(@"\b(whatsapp|telegram|wechat|instagram|facebook|tiktok)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Social();

    [GeneratedRegex(@"\+\d{1,3}[\s.-]?\(?\d{2,4}\)?[\s.-]?\d{3,4}[\s.-]?\d{3,4}\b|\(?\b\d{3}\)?[\s.-]\d{3}[\s.-]\d{4}\b")]
    private static partial Regex Phone();

    public static string Clean(string? text)
    {
        var value = text ?? string.Empty;
        value = Email().Replace(value, " ");
        value = Url().Replace(value, " ");
        value = Phone().Replace(value, " ");
        value = Social().Replace(value, " ");
        return value;
    }

    public static List<string> Violations(string? text)
    {
        var value = text ?? string.Empty;
        var issues = new List<string>();
        if (Email().IsMatch(value)) issues.Add("Đã bỏ email.");
        if (Url().IsMatch(value)) issues.Add("Đã bỏ link ngoài eBay.");
        if (Phone().IsMatch(value)) issues.Add("Đã bỏ số điện thoại.");
        if (Social().IsMatch(value)) issues.Add("Đã bỏ kênh liên hệ ngoài eBay.");
        return issues;
    }

    /// <summary>Tên sàn / nhà cung cấp khác không được xuất hiện trên listing eBay (title, mô tả).</summary>
    [GeneratedRegex(@"\b(amazon|walmart|aliexpress|temu|dropship\w*|drop[- ]ship\w*)('s)?\b", RegexOptions.IgnoreCase)]
    public static partial Regex Supplier();
}

/// <summary>Kiểm / làm sạch title AI viết: ≤ 80 ký tự, không tên nhà cung cấp, không ký tự spam, không viết HOA cả từ dài.</summary>
public static partial class AiTitleRules
{
    public const int MaxLength = 80;
    public const int MinLength = 15;

    [GeneratedRegex(@"\b(amazon|walmart|aliexpress|ebay|temu|dropship\w*|drop[- ]ship\w*)('s)?\b", RegexOptions.IgnoreCase)]
    public static partial Regex Supplier();

    // Giữ chữ, số, khoảng trắng và vài dấu hay gặp trong title eBay; bỏ emoji, !, *, ~, @, |, <>, [] …
    [GeneratedRegex(@"[^\p{L}\p{N}\s&/,.'""%+()#:-]")]
    private static partial Regex Junk();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"\b[A-Z]{5,}\b")]
    private static partial Regex Shouting();

    /// <summary>Thương hiệu hay bị VeRO — AI thêm vào mà dữ liệu gốc không có thì cảnh báo.</summary>
    private static readonly string[] WatchedBrands =
    [
        "Apple", "iPhone", "Samsung", "Sony", "Nike", "Adidas", "Stanley", "Yeti", "Disney", "Marvel", "Lego", "Dyson", "Bose", "Beats",
        "Gucci", "Louis Vuitton", "Chanel", "Pokemon", "Nintendo", "Hello Kitty", "Barbie", "Hot Wheels", "Ninja", "KitchenAid", "Owala"
    ];

    /// <summary>Trả title sạch (null nếu bỏ) và cảnh báo.</summary>
    public static (string? Title, List<string> Warnings) Clean(string? raw, string sourceText)
    {
        var warnings = new List<string>();
        var title = AiContactGuard.Clean(raw);
        if (Supplier().IsMatch(title))
        {
            title = Supplier().Replace(title, " ");
            warnings.Add("Đã bỏ tên nhà cung cấp / sàn khác khỏi title.");
        }

        title = Junk().Replace(title, " ");
        // Từ viết HOA dài → Title Case, trừ khi dữ liệu gốc cũng viết đúng như vậy (thương hiệu: NVIDIA, ASICS, AMOLED…).
        title = Shouting().Replace(title, m => sourceText.Contains(m.Value, StringComparison.Ordinal) ? m.Value : m.Value[..1] + m.Value[1..].ToLowerInvariant());
        title = Spaces().Replace(title, " ").Trim(' ', ',', '-', '/', '.', ':');
        title = Clamp(title);
        if (title.Length < MinLength) return (null, warnings);

        foreach (var brand in WatchedBrands)
        {
            var pattern = $@"\b{Regex.Escape(brand)}\b";
            if (Regex.IsMatch(title, pattern, RegexOptions.IgnoreCase) && !Regex.IsMatch(sourceText, pattern, RegexOptions.IgnoreCase))
            {
                warnings.Add($"Title có \"{brand}\" nhưng dữ liệu gốc không có — kiểm VeRO trước khi dùng.");
            }
        }

        return (title, warnings);
    }

    /// <summary>Cắt ≤ 80 ký tự ở ranh giới từ.</summary>
    public static string Clamp(string title)
    {
        if (title.Length <= MaxLength) return title;
        var cut = title[..MaxLength];
        var space = cut.LastIndexOf(' ');
        return (space > MaxLength / 2 ? cut[..space] : cut).Trim(' ', ',', '-', '/', '.', ':');
    }

    /// <summary>Keyword nóng nào đã có trong title (đủ mọi từ của keyword), keyword nào còn thiếu.</summary>
    public static (List<string> Used, List<string> Missing) Coverage(string title, IReadOnlyList<string> keywords)
    {
        var words = AiKeywordMatcher.Tokens(title).ToHashSet();
        var used = new List<string>();
        var missing = new List<string>();
        foreach (var keyword in keywords)
        {
            var tokens = AiKeywordMatcher.Tokens(keyword);
            if (tokens.Count > 0 && tokens.All(words.Contains)) used.Add(keyword);
            else missing.Add(keyword);
        }

        return (used, missing);
    }
}

/// <summary>Tìm keyword nóng trong kho nghiên cứu khớp với sản phẩm (tối đa 10, khớp nhiều từ trước, rồi điểm cao).</summary>
public static partial class AiKeywordMatcher
{
    public const int MaxKeywords = 10;

    [GeneratedRegex(@"[a-z0-9]+")]
    private static partial Regex Word();

    private static readonly HashSet<string> Stop =
    [
        "the", "and", "for", "with", "from", "set", "pack", "pcs", "piece", "pieces", "new", "inch", "inches", "size", "color", "colors", "black", "white",
        "large", "small", "mini", "best", "top", "high", "quality", "premium", "portable", "home", "use", "your", "you", "our", "this", "that", "per", "each",
        "count", "ct", "lot", "item", "items", "product", "products", "free", "fast", "shipping", "sale", "gift", "gifts", "women", "men", "kids", "adult"
    ];

    public static IReadOnlyList<string> Tokens(string? text) =>
        Word().Matches((text ?? string.Empty).ToLowerInvariant()).Select(m => m.Value)
            .Where(w => w.Length >= 3 && !Stop.Contains(w) && !w.All(char.IsDigit)).Distinct().ToList();

    public static async Task<List<ResearchKeyword>> FindAsync(AppDbContext db, IEnumerable<string?> texts, CancellationToken cancellationToken)
    {
        var productWords = texts.SelectMany(t => Tokens(t)).ToHashSet();
        if (productWords.Count == 0) return [];

        // Từ dài (đặc trưng) trước; mỗi từ một truy vấn nhỏ theo điểm.
        var candidates = new Dictionary<Guid, ResearchKeyword>();
        foreach (var word in productWords.OrderByDescending(w => w.Length).Take(8))
        {
            var rows = await db.ResearchKeywords.AsNoTracking()
                .Where(k => k.Keyword.Contains(word) && (k.Status == ResearchStatus.Active || k.Status == ResearchStatus.Paused) && k.Score != null)
                .OrderByDescending(k => k.Score).Take(40).ToListAsync(cancellationToken);
            foreach (var row in rows) candidates.TryAdd(row.Id, row);
        }

        return candidates.Values
            .Select(k => (Keyword: k, Tokens: Tokens(k.Keyword)))
            .Where(x => x.Tokens.Count > 0)
            .Select(x => (x.Keyword, Overlap: x.Tokens.Count(productWords.Contains) / (double)x.Tokens.Count))
            .Where(x => x.Overlap >= 0.6)
            .OrderByDescending(x => x.Overlap).ThenByDescending(x => x.Keyword.Score)
            .Take(MaxKeywords).Select(x => x.Keyword).ToList();
    }
}

/// <summary>Dựng mô tả HTML sạch từ phần chữ (escape mọi chữ — không nhận HTML tự do từ AI hay người dùng).</summary>
public static partial class AiDescriptionBuilder
{
    public const int MaxIntro = 900;
    public const int MaxFeatures = 8;
    public const int MaxFeature = 220;
    public const int MaxPackage = 6;
    public const int MaxPackageLine = 120;
    public const int MaxSpecs = 20;

    [GeneratedRegex(@"<[^>]*>")]
    private static partial Regex Tag();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    /// <summary>Một dòng chữ: bỏ thẻ HTML, liên hệ ngoài eBay, khoảng trắng thừa; cắt độ dài.</summary>
    public static string Line(string? text, int max)
    {
        var value = Tag().Replace(text ?? string.Empty, " ");
        value = AiContactGuard.Clean(value);
        value = Spaces().Replace(value, " ").Trim().TrimStart('-', '•', '*', ' ');
        return value.Length <= max ? value : value[..max].Trim();
    }

    /// <summary>Sự thật có sẵn (item specifics): chỉ bỏ thẻ HTML, khoảng trắng thừa — không lọc số (năm, MPN, dải model).</summary>
    public static string Fact(string? text, int max)
    {
        var value = Spaces().Replace(Tag().Replace(text ?? string.Empty, " "), " ").Trim();
        return value.Length <= max ? value : value[..max].Trim();
    }

    /// <summary>Chữ AI viết cho mô tả: như <see cref="Line"/> và bỏ tên sàn / nhà cung cấp khác.</summary>
    public static string AiLine(string? text, int max) => Line(AiContactGuard.Supplier().Replace(text ?? string.Empty, " "), max);

    public static List<string> AiLines(IEnumerable<string?>? lines, int maxItems, int maxLength) =>
        (lines ?? []).Select(l => AiLine(l, maxLength)).Where(l => l.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Take(maxItems).ToList();

    public static List<string> Lines(IEnumerable<string?>? lines, int maxItems, int maxLength) =>
        (lines ?? []).Select(l => Line(l, maxLength)).Where(l => l.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Take(maxItems).ToList();

    public static string Html(string intro, IReadOnlyList<string> features, IReadOnlyList<AiSpecDto> specs, IReadOnlyList<string> package)
    {
        static string E(string text) => WebUtility.HtmlEncode(text);
        var html = new System.Text.StringBuilder();
        if (intro.Length > 0) html.Append("<p>").Append(E(intro)).Append("</p>");
        if (features.Count > 0)
        {
            html.Append("<h3>Features</h3><ul>");
            foreach (var feature in features) html.Append("<li>").Append(E(feature)).Append("</li>");
            html.Append("</ul>");
        }

        if (specs.Count > 0)
        {
            html.Append("<h3>Specifications</h3><table>");
            foreach (var spec in specs) html.Append("<tr><th>").Append(E(spec.Name)).Append("</th><td>").Append(E(spec.Value)).Append("</td></tr>");
            html.Append("</table>");
        }

        if (package.Count > 0)
        {
            html.Append("<h3>Package Includes</h3><ul>");
            foreach (var line in package) html.Append("<li>").Append(E(line)).Append("</li>");
            html.Append("</ul>");
        }

        return html.ToString();
    }
}

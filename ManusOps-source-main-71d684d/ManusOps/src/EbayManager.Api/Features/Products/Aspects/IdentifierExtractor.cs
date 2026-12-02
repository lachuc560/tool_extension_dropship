using System.Text.RegularExpressions;

namespace EbayManager.Api.Features.Products.Aspects;

public static class IdentifierExtractor
{
    public static IReadOnlyList<ExtractedIdentifier> Extract(IEnumerable<AspectInput> specifics,
        string? sourceUrl, string? title, string? description)
    {
        var result = new List<ExtractedIdentifier>();
        void Add(string name, string value, string from)
        {
            var normalized = NormalizeIdentifier(name, value);
            // Thứ tự bằng chứng: specifics > URL > title > description. Không ghi đè mã đã có bằng chứng mạnh hơn.
            if (normalized is not null && result.All(x => x.Name != name)) result.Add(new(name, normalized, from));
        }
        foreach (var input in specifics)
        {
            var name = IdentifierName(input.Name, input.Value);
            if (name is not null) Add(name, input.Value, input.Name);
        }
        foreach (var (text, from) in new[] { (sourceUrl, "SourceUrl"), (title, "Title"), (description, "Description") })
        {
            if (string.IsNullOrWhiteSpace(text)) continue;
            var decoded = from == "SourceUrl" ? Uri.UnescapeDataString(text) : text;
            // ISBN-13 phải có tiền tố sách 978/979 và checksum; không lấy ID nội bộ 10 số từ URL Walmart.
            foreach (Match match in Regex.Matches(decoded, @"(?<![a-zA-Z0-9])97[89](?:[\s-]?\d){10}(?!\d)"))
                Add("ISBN", match.Value, from);
            foreach (Match match in Regex.Matches(decoded,
                @"\b(ISBN(?:[- ]?1[03])?|UPC|EAN|GTIN)\s*[:=#-]?\s*((?:\d[\s-]?){9,13}[\dXx])(?!\d)", RegexOptions.IgnoreCase))
            {
                var name = IdentifierName(match.Groups[1].Value, match.Groups[2].Value);
                if (name is not null) Add(name, match.Groups[2].Value, from);
            }
            // Brand/MPN chỉ đọc nhãn rõ ràng; tên đầu tiên trong tiêu đề không đủ chứng cứ là thương hiệu.
            foreach (Match match in Regex.Matches(decoded,
                @"\b(Brand(?: name)?|MPN|Manufacturer part number|Item model number)\s*[:=]\s*([^\r\n;|&?]+)", RegexOptions.IgnoreCase))
            {
                var name = IdentifierName(match.Groups[1].Value, match.Groups[2].Value);
                if (name is not null) Add(name, match.Groups[2].Value.Trim().TrimEnd('.'), from);
            }
        }
        if (!string.IsNullOrWhiteSpace(title))
        {
            // Chỉ bỏ nhãn bìa và ISBN ghi rõ; giữ nguyên nội dung tiêu đề, không tự sáng tác Book Title.
            var bookTitle = Regex.Replace(title, @"\s*\((?:Hardcover|Hardback|Paperback|Softcover)\)", "", RegexOptions.IgnoreCase);
            bookTitle = Regex.Replace(bookTitle, @"\s*\bISBN(?:[- ]?1[03])?\s*[:#]?\s*[\dXx -]+$", "", RegexOptions.IgnoreCase);
            bookTitle = AspectValueCleaner.CollapseWhitespace(bookTitle);
            if (!AspectValueCleaner.IsGarbage(bookTitle)) result.Add(new("Book Title", bookTitle, "Title"));
        }
        return result;
    }

    public static string? IdentifierName(string name, string value) => AspectNameNormalizer.Normalize(name) switch
    {
        "isbn" or "isbn10" or "isbn13" => "ISBN",
        "upc" => "UPC",
        "ean" => "EAN",
        "gtin" => Digits(value).Length switch { 12 => "UPC", 13 => "EAN", _ => null },
        "mpn" or "manufacturerpartnumber" or "itemmodelnumber" or "model" => "MPN",
        "brand" or "brandname" => "Brand",
        _ => null
    };

    public static string? NormalizeIdentifier(string name, string value)
    {
        value = AspectValueCleaner.CollapseWhitespace(value);
        if (AspectValueCleaner.IsGarbage(value)) return null;
        var digits = Digits(value);
        return AspectNameNormalizer.Normalize(name) switch
        {
            "isbn" => ValidIsbn(digits) ? digits.ToUpperInvariant() : null,
            "upc" => digits.Length == 12 && digits.All(char.IsAsciiDigit) ? digits : null,
            "ean" => digits.Length == 13 && digits.All(char.IsAsciiDigit) ? digits : null,
            _ => value
        };
    }

    private static string Digits(string value) => Regex.Replace(value, @"[\s-]", "");

    private static bool ValidIsbn(string value)
    {
        if (value.Length == 13 && (value.StartsWith("978") || value.StartsWith("979")) && value.All(char.IsAsciiDigit))
            return value.Select((c, i) => (c - '0') * (i % 2 == 0 ? 1 : 3)).Sum() % 10 == 0;
        // ISBN-10 dùng checksum riêng, cho phép X ở cuối để không nhận nhầm một chuỗi 10 số bất kỳ.
        if (value.Length != 10 || !value[..9].All(char.IsAsciiDigit)
            || !(char.IsAsciiDigit(value[9]) || value[9] is 'X' or 'x')) return false;
        return (value[..9].Select((c, i) => (c - '0') * (10 - i)).Sum() + (value[9] is 'X' or 'x' ? 10 : value[9] - '0')) % 11 == 0;
    }
}

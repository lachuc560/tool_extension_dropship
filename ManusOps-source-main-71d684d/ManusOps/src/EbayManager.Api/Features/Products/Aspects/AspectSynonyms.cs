using EbayManager.Api.Integrations.Ebay;

namespace EbayManager.Api.Features.Products.Aspects;

public static class AspectSynonyms
{
    private static readonly IReadOnlyDictionary<string, Dictionary<string, string[]>> Tables =
        new Dictionary<string, Dictionary<string, string[]>>(StringComparer.OrdinalIgnoreCase)
        {
            ["*"] = new()
            {
                // Hai nguồn gọi kiểu bìa sách khác nhau nhưng cùng là Format trên eBay.
                ["bookformat"] = ["Format"], ["format"] = ["Format"],
                // Tên bộ sách không phải số thứ tự của một cuốn trong bộ.
                ["seriestitle"] = ["Book Series"], ["bookseries"] = ["Book Series"],
                // Nguồn thường chứa cả ngày, cleaner sẽ chỉ giữ năm xuất bản có trong dữ liệu.
                ["publicationdate"] = ["Publication Year"], ["publicationyear"] = ["Publication Year"],
                // Publisher là nhà xuất bản được nguồn ghi rõ, không suy từ nhãn hàng.
                ["publisher"] = ["Publisher"],
                // Giữ nguyên ngôn ngữ nguồn, không suy theo marketplace.
                ["language"] = ["Language"],
                // Có danh mục gọi thể loại là Genre, có danh mục chỉ có Topic; ưu tiên tên đúng nghĩa trước.
                ["genre"] = ["Genre", "Topic"], ["subject"] = ["Topic", "Genre"],
                // Nguồn sách có thể đặt người đóng góp ở contributor; chỉ ghép khi schema có Author.
                ["author"] = ["Author"], ["contributor"] = ["Author"],
                // Đây là số trang, không nhầm với số cuốn hoặc số thứ tự trong bộ.
                ["numberofpages"] = ["Number of Pages"], ["pagecount"] = ["Number of Pages"],
                // Tên thương hiệu đã có bằng chứng trực tiếp từ nguồn.
                ["brand"] = ["Brand"], ["brandname"] = ["Brand"],
                // Các nhãn này chỉ mã model do nhà sản xuất đặt, không dùng mã niêm yết ASIN.
                ["manufacturerpartnumber"] = ["MPN"], ["itemmodelnumber"] = ["MPN"], ["model"] = ["MPN"],
                // UPC/EAN/ISBN phải qua kiểm tra định dạng ở IdentifierExtractor trước khi sử dụng.
                ["upc"] = ["UPC"], ["gtin"] = ["UPC", "EAN"], ["ean"] = ["EAN"],
                ["isbn"] = ["ISBN"], ["isbn10"] = ["ISBN"], ["isbn13"] = ["ISBN"],
                // Khác biệt chính tả Anh/Mỹ không làm thay đổi ý nghĩa màu sắc.
                ["color"] = ["Color"], ["colour"] = ["Color"],
                // Chất vải là chất liệu; không suy ra tỷ lệ thành phần còn thiếu.
                ["material"] = ["Material"], ["fabrictype"] = ["Material"],
                // Chỉ dùng kích thước đã có, không quy đổi hệ size giữa các thị trường.
                ["size"] = ["Size"]
            },
            ["Walmart"] = new()
            {
                // Walmart dùng Series title cho tên bộ sách (không dùng Number in series).
                ["seriestitle"] = ["Book Series"]
            },
            ["Amazon"] = new()
            {
                // Product details của Amazon đặt mã nhà sản xuất ở Item model number, còn ASIN là mã sàn.
                ["itemmodelnumber"] = ["MPN"],
                // Product facts của quần áo dùng Fabric type để ghi thành phần vải.
                ["fabrictype"] = ["Material"]
            },
            ["AliExpress"] = new()
            {
                // Product specifications dùng Brand Name và Model Number cho hai trường riêng biệt.
                ["brandname"] = ["Brand"], ["modelnumber"] = ["MPN"]
            },
            ["Zoro"] = new()
            {
                // Zoro viết tắt mã model của nhà sản xuất; không dùng Zoro # (mã nội bộ nhà bán).
                ["mfrmodel"] = ["MPN"], ["mfrmodelnumber"] = ["MPN"], ["mfrpartnumber"] = ["MPN"]
            },
            ["Staples"] = new()
            {
                // Mã nhà sản xuất khác Item # của Staples, chỉ trường ghi rõ này được dùng làm MPN.
                ["manufacturerpartnumber"] = ["MPN"], ["modelno"] = ["MPN"]
            },
            ["Etsy"] = new()
            {
                // Etsy ghi Materials ở dạng số nhiều dù eBay dùng tên Material.
                ["materials"] = ["Material"]
            }
        };

    public static CategoryAspect? Resolve(string source, string name, IReadOnlyList<CategoryAspect> aspects)
    {
        var normalized = AspectNameNormalizer.Normalize(name);
        // Chỉ dùng ngoại lệ Brand=tác giả của Walmart khi schema rõ ràng là sách và không có ô Brand.
        // Ngoài ngữ cảnh này, đổi thương hiệu thành tác giả sẽ bịa dữ liệu.
        if (source.Equals("Walmart", StringComparison.OrdinalIgnoreCase) && normalized == "brand"
            && Find(aspects, "Book Title") is not null && Find(aspects, "Brand") is null)
        {
            var author = Find(aspects, "Author");
            if (author is not null) return author;
        }
        var exact = Find(aspects, name);
        if (exact is not null) return exact;
        foreach (var tableName in new[] { source, "*" })
        {
            if (!Tables.TryGetValue(tableName, out var table) || !table.TryGetValue(normalized, out var candidates)) continue;
            foreach (var candidate in candidates)
            {
                var aspect = Find(aspects, candidate);
                if (aspect is not null) return aspect;
            }
        }
        return null;
    }

    public static CategoryAspect? Find(IReadOnlyList<CategoryAspect> aspects, string name) =>
        aspects.FirstOrDefault(a => AspectNameNormalizer.Normalize(a.Name) == AspectNameNormalizer.Normalize(name));
}

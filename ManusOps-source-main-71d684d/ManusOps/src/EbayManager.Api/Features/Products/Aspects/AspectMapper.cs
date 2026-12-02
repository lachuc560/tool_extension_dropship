using EbayManager.Api.Integrations.Ebay;
using System.Text.RegularExpressions;

namespace EbayManager.Api.Features.Products.Aspects;

public static class AspectMapper
{
    public static AspectMappingResult Map(string sourceName, IEnumerable<AspectInput> sourceSpecifics,
        IReadOnlyList<CategoryAspect> aspects, IReadOnlyList<ExtractedIdentifier> identifiers,
        IReadOnlyList<AspectInput>? existingAspects = null)
    {
        var result = new AspectMappingResult();
        var protectedNames = new HashSet<string>();
        foreach (var existing in existingAspects ?? [])
        {
            var aspect = AspectSynonyms.Resolve(sourceName, existing.Name, aspects);
            if (aspect is null || !existing.Source.Equals("user", StringComparison.OrdinalIgnoreCase)
                || string.IsNullOrWhiteSpace(existing.Value)) continue;
            // Giá trị đã duyệt giữ nguyên cả cách viết; không cleaner, tách MULTI hay đổi tên theo nguồn crawl.
            protectedNames.Add(AspectNameNormalizer.Normalize(aspect.Name));
            result.Mapped.Add(new(aspect.Name, existing.Value, existing.Name, 1, "user"));
        }

        void MapValue(CategoryAspect aspect, string value, string from, double confidence)
        {
            if (protectedNames.Contains(AspectNameNormalizer.Normalize(aspect.Name)))
            {
                if (!result.Mapped.Any(x => x.AspectName == aspect.Name && x.Value == value))
                    result.Unmapped.Add(new(from, value, "Giữ nguyên giá trị người dùng đã nhập"));
                return;
            }
            foreach (var part in Split(value, aspect))
            {
                if (AspectValueCleaner.IsGarbage(part))
                {
                    result.Dropped.Add(new(from, part, "Giá trị rỗng hoặc placeholder của nguồn"));
                    continue;
                }
                var candidate = part;
                if (AspectNameNormalizer.Normalize(aspect.Name) is "isbn" or "upc" or "ean" or "mpn")
                {
                    var valid = IdentifierExtractor.NormalizeIdentifier(aspect.Name, candidate);
                    if (valid is null)
                    {
                        result.Unmapped.Add(new(from, part, "Mã định danh không hợp lệ hoặc sai checksum"));
                        continue;
                    }
                    candidate = valid;
                }
                var cleaned = AspectValueCleaner.Clean(candidate, aspect);
                if (cleaned.Value is null)
                {
                    result.Unmapped.Add(new(from, part, cleaned.Reason!));
                    continue;
                }
                if (cleaned.Warning is not null) result.Warnings.Add(cleaned.Warning);
                if (result.Mapped.Any(x => x.AspectName == aspect.Name && x.Value.Equals(cleaned.Value, StringComparison.OrdinalIgnoreCase))) continue;
                if (!aspect.Cardinality.Equals("MULTI", StringComparison.OrdinalIgnoreCase) && result.Mapped.Any(x => x.AspectName == aspect.Name))
                {
                    result.Warnings.Add($"{aspect.Name}: eBay chỉ nhận một giá trị; giữ giá trị đầu tiên, cần kiểm tra phần chưa ghép.");
                    result.Unmapped.Add(new(from, part, "Aspect SINGLE đã có giá trị đầu tiên"));
                    continue;
                }
                result.Mapped.Add(new(aspect.Name, cleaned.Value, from, confidence));
            }
        }

        foreach (var input in sourceSpecifics)
        {
            var clean = AspectValueCleaner.Clean(input.Value);
            if (clean.Value is null)
            {
                result.Dropped.Add(new(input.Name, input.Value, clean.Reason!));
                continue;
            }
            var target = AspectSynonyms.Resolve(sourceName, input.Name, aspects);
            // GTIN 13 chữ số là EAN; không biến thành UPC chỉ vì danh mục có ô UPC.
            if (AspectNameNormalizer.Normalize(input.Name) == "gtin")
                target = AspectSynonyms.Find(aspects, IdentifierExtractor.IdentifierName(input.Name, clean.Value) ?? "");
            if (target is null)
            {
                result.Unmapped.Add(new(input.Name, input.Value, "Chưa có aspect eBay tương ứng trong danh mục"));
                continue;
            }
            MapValue(target, input.Value.Trim(), input.Name,
                AspectNameNormalizer.Normalize(input.Name) == AspectNameNormalizer.Normalize(target.Name) ? 1 : 0.95);
        }
        foreach (var identifier in identifiers)
        {
            var target = AspectSynonyms.Find(aspects, identifier.Name);
            // Chứng cứ suy từ URL/title chỉ bổ sung ô còn trống, không thay thế specifics đã ghép.
            if (target is null || result.Mapped.Any(x => x.AspectName == target.Name)) continue;
            MapValue(target, identifier.Value, identifier.FromName, 0.95);
        }
        return result;
    }

    private static IEnumerable<string> Split(string value, CategoryAspect aspect)
    {
        var name = AspectNameNormalizer.Normalize(aspect.Name);
        // Phải dùng cùng quy tắc bỏ whitespace như cleaner trước khi coi dấu phẩy là dấu phân cách.
        if (aspect.Values.Any(x => AspectValueCleaner.SelectionKey(x) == AspectValueCleaner.SelectionKey(value))) return [value];
        // Dấu phẩy trong ngày, tên tác giả/nhà xuất bản hoặc thành phần vải không phải dấu phân cách danh sách.
        if (name is "publicationyear" or "booktitle") return [value];
        var separators = name is "publisher" or "author" or "brand" or "material" or "mpn" ? @"[;|\r\n]+" : @"[,;|\r\n]+";
        return Regex.Split(value, separators).Select(x => x.Trim()).Where(x => x.Length > 0);
    }

    public static bool IsRequired(CategoryAspect aspect) => aspect.Required || aspect.Usage.Equals("REQUIRED", StringComparison.OrdinalIgnoreCase);
    public static bool IsRecommended(CategoryAspect aspect) => aspect.Recommended || aspect.Usage.Equals("RECOMMENDED", StringComparison.OrdinalIgnoreCase);
}

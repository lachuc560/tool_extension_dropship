using System.Globalization;
using System.Text;

namespace EbayManager.Api.Features.Products.Aspects;

public static class AspectNameNormalizer
{
    public static string Normalize(string? name)
    {
        // Nguồn có dấu, ký tự ẩn và dấu ':'; bỏ chúng để tên cùng nghĩa vẫn ghép được.
        var result = new StringBuilder();
        foreach (var c in (name ?? string.Empty).Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c)) result.Append(c is 'đ' or 'Đ' ? 'd' : char.ToLowerInvariant(c));
        }
        return result.ToString();
    }
}

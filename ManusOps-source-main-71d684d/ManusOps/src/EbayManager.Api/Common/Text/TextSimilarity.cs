using System.Text.RegularExpressions;

namespace EbayManager.Api.Common.Text;

public static class TextSimilarity
{
    public static double WordOverlapPercent(string? a, string? b)
    {
        var left = Words(a); var right = Words(b);
        var union = left.Union(right).Count();
        return union == 0 ? 100 : Math.Round(100d * left.Intersect(right).Count() / union, 2);
    }
    private static HashSet<string> Words(string? text) => Regex.Matches((text ?? "").ToLowerInvariant(), @"[\p{L}\p{N}]{2,}")
        .Select(m => m.Value).ToHashSet(StringComparer.Ordinal);
}

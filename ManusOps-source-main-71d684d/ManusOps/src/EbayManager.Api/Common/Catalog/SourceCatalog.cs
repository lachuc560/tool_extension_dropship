using EbayManager.Api.Entities;

namespace EbayManager.Api.Common.Catalog;

public static class SourceCatalog
{
    public static readonly IReadOnlyList<string> DropshipSources =
        ["AliExpress", "Amazon", "Walmart", "Zoro", "Staples", "Ebay", "Website"];

    public static readonly IReadOnlyList<string> PodSources =
        ["Etsy", "Amazon", "Ebay", "Website"];

    public static string InferDropshipSource(string? sourceSite, string? sourceUrl)
    {
        var host = string.Empty;
        if (!string.IsNullOrWhiteSpace(sourceUrl) && Uri.TryCreate(sourceUrl.Trim(), UriKind.Absolute, out var uri))
        {
            host = uri.Host.ToLowerInvariant();
        }

        var combined = $"{host} {(sourceSite ?? string.Empty).Trim().ToLowerInvariant()}";
        if (combined.Contains("amazon.")) return "Amazon";
        if (combined.Contains("walmart.")) return "Walmart";
        if (combined.Contains("aliexpress.")) return "AliExpress";
        if (combined.Contains("zoro.")) return "Zoro";
        if (combined.Contains("staples.")) return "Staples";
        if (combined.Contains("ebay.")) return "Ebay";
        return "Website";
    }

    public static IReadOnlyList<string> For(CatalogChannel channel) =>
        channel == CatalogChannel.Pod ? PodSources : DropshipSources;

    public static bool TryCanonicalize(CatalogChannel channel, string? source, out string canonical)
    {
        var value = (source ?? string.Empty).Trim();
        var match = For(channel).FirstOrDefault(s => s.Equals(value, StringComparison.OrdinalIgnoreCase));
        canonical = match ?? string.Empty;
        return match is not null;
    }

    public static string AllowedLabel(CatalogChannel channel) => string.Join(", ", For(channel));
}

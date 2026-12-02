using EbayManager.Api.Common.Errors;
using EbayManager.Api.Entities;

namespace EbayManager.Api.Common.Catalog;

public static class CatalogRules
{
    public static CatalogChannel ParseChannel(string? value, CatalogChannel fallback = CatalogChannel.Dropship)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        if (!Enum.TryParse<CatalogChannel>(value, true, out var channel) || !Enum.IsDefined(channel))
        {
            throw new AppException(400, "Channel phải là Dropship hoặc Pod.", "validation_error",
                new Dictionary<string, string[]> { ["channel"] = ["Dropship hoặc Pod."] });
        }

        return channel;
    }

    public static PodKind ParsePodKind(CatalogChannel channel, string? value)
    {
        if (channel == CatalogChannel.Dropship)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Equals(nameof(PodKind.None), StringComparison.OrdinalIgnoreCase))
            {
                return PodKind.None;
            }

            throw new AppException(400, "Dropship không dùng loại POD. Để trống hoặc None.", "validation_error",
                new Dictionary<string, string[]> { ["podKind"] = ["Dropship không nhận TShirt2D/TShirt3D/Poster."] });
        }

        if (!Enum.TryParse<PodKind>(value, true, out var kind) || kind == PodKind.None || !Enum.IsDefined(kind))
        {
            throw new AppException(400, "POD cần loại TShirt2D, TShirt3D hoặc Poster.", "validation_error",
                new Dictionary<string, string[]> { ["podKind"] = ["Chọn TShirt2D, TShirt3D hoặc Poster."] });
        }

        return kind;
    }

    public static string ApplyTokens(string pattern, Product product)
    {
        var kind = KindLabel(product.PodKind);
        return (pattern ?? string.Empty)
            .Replace("{{title}}", product.Title ?? string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("{{sku}}", product.Sku ?? string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("{{description}}", product.Description ?? string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("{{kind}}", kind, StringComparison.OrdinalIgnoreCase)
            .Replace("{{channel}}", product.Channel.ToString(), StringComparison.OrdinalIgnoreCase)
            .Trim();
    }

    public static string KindLabel(PodKind kind) => kind switch
    {
        PodKind.TShirt2D => "2D T-Shirt",
        PodKind.TShirt3D => "3D T-Shirt",
        PodKind.Poster => "Poster",
        _ => string.Empty
    };

    public static string ClampTitle(string title)
    {
        var value = title.Trim();
        return value.Length <= 80 ? value : value[..80].Trim();
    }
}

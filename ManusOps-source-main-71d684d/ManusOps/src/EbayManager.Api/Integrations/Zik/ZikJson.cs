using System.Globalization;
using System.Text;
using System.Text.Json;

namespace EbayManager.Api.Integrations.Zik;

/// <summary>Đọc JSON của ZIK kiểu chịu lỗi: số có thể là chuỗi, trường có thể thiếu hoặc null.</summary>
internal static class ZikJson
{
    public static string? Str(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var value)) return null;
        var text = value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null
        };
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    public static decimal? Dec(JsonElement element, string name)
    {
        var text = Str(element, name);
        return decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    public static int? Int(JsonElement element, string name)
    {
        var number = Dec(element, name);
        return number is null || number > int.MaxValue || number < int.MinValue ? null : (int)Math.Round(number.Value);
    }

    public static long? Long(JsonElement element, string name)
    {
        var text = Str(element, name);
        return long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    public static bool Bool(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var value)) return false;
        return value.ValueKind == JsonValueKind.True
            || (value.ValueKind == JsonValueKind.String && bool.TryParse(value.GetString(), out var parsed) && parsed);
    }

    public static DateTimeOffset? Date(JsonElement element, string name)
    {
        var text = Str(element, name);
        // ZIK trả giờ UTC không kèm múi ("2026-10-10T15:22:08.21").
        return DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var value)
            ? value
            : null;
    }

    public static IEnumerable<JsonElement> Array(JsonElement element)
    {
        return element.ValueKind == JsonValueKind.Array ? element.EnumerateArray() : [];
    }

    /// <summary>Hạn (claim exp) của JWT — không kiểm chữ ký, chỉ để biết khi nào phải đăng nhập lại.</summary>
    public static DateTimeOffset? JwtExpiry(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        var parts = token.Split('.');
        if (parts.Length != 3) return null;
        try
        {
            var payload = parts[1].Replace('-', '+').Replace('_', '/');
            payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
            using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(payload)));
            return doc.RootElement.TryGetProperty("exp", out var exp) && exp.TryGetInt64(out var seconds)
                ? DateTimeOffset.FromUnixTimeSeconds(seconds)
                : null;
        }
        catch (FormatException)
        {
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static bool LooksLikeJwt(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.StartsWith("ey", StringComparison.Ordinal) && value.Count(c => c == '.') == 2;
}

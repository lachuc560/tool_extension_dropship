using System.Text.RegularExpressions;

namespace EbayManager.Api.Common.Logging;

public static partial class SensitiveDataRedactor
{
    // "access_token":"v^1.1#i^1#..."  /  access_token=abc  /  client_secret: xyz
    [GeneratedRegex("""(?<key>"?(?:access_token|refresh_token|client_secret|client_id|id_token|password|authorization)"?\s*[:=]\s*"?)(?<value>[^"',&\s]+)""", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex KeyValuePattern();

    // Bearer v^1.1#i^1#f^0#... (token eBay có ^ và #, không chỉ [A-Za-z0-9._-])
    [GeneratedRegex("""(?<prefix>\b(?:Bearer|Basic)\s+)(?<value>[^\s"',]+)""", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex BearerPattern();

    public static string Redact(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var redacted = BearerPattern().Replace(value, "${prefix}[REDACTED]");
        return KeyValuePattern().Replace(redacted, "${key}[REDACTED]");
    }

    public static bool ContainsSecret(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        return value.Contains("access_token", StringComparison.OrdinalIgnoreCase)
            || value.Contains("refresh_token", StringComparison.OrdinalIgnoreCase)
            || value.Contains("client_secret", StringComparison.OrdinalIgnoreCase)
            || value.Contains("Bearer ", StringComparison.OrdinalIgnoreCase);
    }
}

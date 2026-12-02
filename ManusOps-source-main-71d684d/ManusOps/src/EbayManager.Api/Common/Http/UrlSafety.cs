using System.Net;
using System.Net.Sockets;

namespace EbayManager.Api.Common.Http;

public static class UrlSafety
{
    public const int MaxImages = 12;

    public static bool TryValidatePublicHttps(string? value, bool resolveDns, out Uri uri, out string error)
    {
        uri = null!;
        if (string.IsNullOrWhiteSpace(value) || !Uri.TryCreate(value.Trim(), UriKind.Absolute, out uri!))
        {
            error = "URL không hợp lệ.";
            return false;
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            error = "Chỉ chấp nhận HTTPS.";
            return false;
        }

        var host = uri.Host.Trim().TrimEnd('.');
        if (string.IsNullOrWhiteSpace(host)
            || host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || host.Equals("127.0.0.1")
            || host.Equals("::1")
            || host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".local", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".internal", StringComparison.OrdinalIgnoreCase))
        {
            error = "Không được dùng URL nội bộ.";
            return false;
        }

        if (IPAddress.TryParse(host, out var literalIp) && IsBlocked(literalIp))
        {
            error = "Không được dùng IP nội bộ.";
            return false;
        }

        if (resolveDns && !IPAddress.TryParse(host, out _))
        {
            try
            {
                var addresses = Dns.GetHostAddresses(host);
                if (addresses.Length == 0 || addresses.Any(IsBlocked))
                {
                    error = "Host trỏ tới mạng nội bộ, đã bị chặn.";
                    return false;
                }
            }
            catch (Exception)
            {
                error = "Không phân giải được host.";
                return false;
            }
        }

        error = string.Empty;
        return true;
    }

    public static List<string> SanitizeImageUrls(IEnumerable<string>? images, bool resolveDns, out List<string> warnings)
    {
        warnings = [];
        var unique = new List<string>();
        foreach (var raw in images ?? [])
        {
            if (unique.Count >= MaxImages)
            {
                warnings.Add($"Chỉ giữ tối đa {MaxImages} ảnh.");
                break;
            }

            if (!TryValidatePublicHttps(raw, resolveDns, out var uri, out var error))
            {
                warnings.Add(error);
                continue;
            }

            var normalized = uri.GetLeftPart(UriPartial.Path);
            if (unique.Contains(normalized, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            unique.Add(uri.ToString());
        }

        return unique;
    }

    public static bool IsBlocked(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any))
        {
            return true;
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var bytes = address.GetAddressBytes();
            return bytes[0] == 10
                || bytes[0] == 127
                || bytes[0] == 0
                || (bytes[0] == 169 && bytes[1] == 254)
                || (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31)
                || (bytes[0] == 192 && bytes[1] == 168)
                || (bytes[0] == 100 && bytes[1] >= 64 && bytes[1] <= 127)
                // 192.0.0.0/24 (IETF), 198.18.0.0/15 (benchmark), 224.0.0.0/4 multicast, 240.0.0.0/4 dành riêng + broadcast.
                || (bytes[0] == 192 && bytes[1] == 0 && bytes[2] == 0)
                || (bytes[0] == 198 && (bytes[1] == 18 || bytes[1] == 19))
                || bytes[0] >= 224;
        }

        if (address.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return true;
        }

        if (address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6UniqueLocal || address.IsIPv6Multicast)
        {
            return true;
        }

        // IPv6 nhúng IPv4 (::a.b.c.d, NAT64 64:ff9b::/96, 6to4 2002::/16) — gỡ IPv4 ra kiểm lại (AUDIT 2026-11-04).
        var v6 = address.GetAddressBytes();
        if (v6.Take(12).All(b => b == 0))
        {
            return IsBlocked(new IPAddress(v6[12..16]));
        }

        if (v6[0] == 0x00 && v6[1] == 0x64 && v6[2] == 0xff && v6[3] == 0x9b && v6.Skip(4).Take(8).All(b => b == 0))
        {
            return IsBlocked(new IPAddress(v6[12..16]));
        }

        if (v6[0] == 0x20 && v6[1] == 0x02)
        {
            return IsBlocked(new IPAddress(v6[2..6]));
        }

        return false;
    }

    /// <summary>
    /// ConnectCallback cho SocketsHttpHandler: tự phân giải DNS rồi chỉ kết nối vào IP đã kiểm là công khai,
    /// chặn DNS rebinding (kiểm lúc validate ra IP công khai, lúc kết nối lại ra IP nội bộ). Khi đi qua proxy
    /// (host kết nối ≠ host của request) thì không can thiệp — proxy do máy chủ cấu hình.
    /// </summary>
    public static async ValueTask<Stream> ConnectToPublicAddressAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        var endpoint = context.DnsEndPoint;
        var requestHost = context.InitialRequestMessage.RequestUri?.IdnHost;
        var direct = requestHost is null || string.Equals(requestHost.Trim('[', ']'), endpoint.Host.Trim('[', ']'), StringComparison.OrdinalIgnoreCase);

        var addresses = IPAddress.TryParse(endpoint.Host.Trim('[', ']'), out var literal)
            ? [literal]
            : await Dns.GetHostAddressesAsync(endpoint.Host, cancellationToken);
        if (addresses.Length == 0 || (direct && addresses.Any(IsBlocked)))
        {
            throw new HttpRequestException("Host trỏ tới mạng nội bộ, đã bị chặn.");
        }

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(addresses, endpoint.Port, cancellationToken);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}

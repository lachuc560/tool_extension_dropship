namespace EbayManager.Api.Integrations.Media;

/// <summary>
/// Tệp ảnh của app lưu trên VPS (thư mục media, gắn vào container api ở /app/media, deploy không xóa). Phục vụ công khai ở /media/… — tên tệp GUID
/// không đoán được; eBay tải ảnh chính từ đây khi đăng listing.
/// </summary>
public interface IMediaStore
{
    string Root { get; }

    /// <summary>Ghi tệp vào thư mục con (mockups/yyyy/MM, assets, templates…), trả đường dẫn tương đối dùng sau /media/.</summary>
    Task<string> SaveAsync(byte[] bytes, string folder, string extension, CancellationToken cancellationToken);

    void Delete(string? relativePath);

    /// <summary>Đọc tệp media của app (đường dẫn đã kiểm, ≤ maxBytes); null nếu không có.</summary>
    Task<byte[]?> ReadAsync(string relativePath, long maxBytes, CancellationToken cancellationToken);
}

public partial class FileMediaStore : IMediaStore
{
    public FileMediaStore(string root) => Root = Path.GetFullPath(root);

    public string Root { get; }

    /// <summary>MEDIA_ROOT, mặc định thư mục media cạnh ứng dụng (/app/media trong container).</summary>
    public static string ResolveRoot(IConfiguration configuration, IHostEnvironment environment) =>
        string.IsNullOrWhiteSpace(configuration["MEDIA_ROOT"]) ? Path.Combine(environment.ContentRootPath, "media") : configuration["MEDIA_ROOT"]!;

    public async Task<string> SaveAsync(byte[] bytes, string folder, string extension, CancellationToken cancellationToken)
    {
        var safeFolder = string.Join('/', folder.Split('/', StringSplitOptions.RemoveEmptyEntries).Where(p => p.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')));
        var relative = $"{safeFolder}/{Guid.NewGuid():N}.{extension.TrimStart('.').ToLowerInvariant()}";
        var full = Full(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        var temp = full + ".tmp";
        await File.WriteAllBytesAsync(temp, bytes, cancellationToken);
        File.Move(temp, full, overwrite: true);
        return relative;
    }

    public void Delete(string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || !SafeRelative().IsMatch(relativePath)) return;
        var full = Full(relativePath);
        if (File.Exists(full)) File.Delete(full);
    }

    public async Task<byte[]?> ReadAsync(string relativePath, long maxBytes, CancellationToken cancellationToken)
    {
        if (!SafeRelative().IsMatch(relativePath)) return null;
        var info = new FileInfo(Full(relativePath));
        if (!info.Exists || info.Length > maxBytes) return null;
        return await File.ReadAllBytesAsync(info.FullName, cancellationToken);
    }

    private string Full(string relative)
    {
        var full = Path.GetFullPath(Path.Combine(Root, relative.TrimStart('/')));
        if (!full.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Đường dẫn media ra ngoài thư mục media.");
        }

        return full;
    }

    /// <summary>"/media/…" cho trình duyệt (cùng nguồn — canvas không bị khóa).</summary>
    public static string RelativeUrl(string relativePath) => "/media/" + relativePath.TrimStart('/');

    /// <summary>
    /// Đường dẫn tương đối trong media từ URL "/media/…" (tương đối) hoặc "https://host/media/…" khi host là của app (ownHosts);
    /// chỉ nhận dạng thư mục / tên mà app tự đặt (chữ, số, - _), đuôi .jpg / .png — không "..", không "//", không đường dẫn tuyệt đối.
    /// </summary>
    public static string? RelativeFromUrl(string? url, IReadOnlyCollection<string>? ownHosts = null)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        string path;
        if (url.StartsWith("/media/", StringComparison.Ordinal)) path = url;
        else if (ownHosts is { Count: > 0 } && Uri.TryCreate(url, UriKind.Absolute, out var absolute) && absolute.Scheme is "https" or "http"
                 && ownHosts.Contains(absolute.Authority, StringComparer.OrdinalIgnoreCase))
        {
            path = absolute.AbsolutePath;
        }
        else return null;

        var relative = path["/media/".Length..];
        return SafeRelative().IsMatch(relative) ? relative : null;
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^([A-Za-z0-9_-]+/){1,4}[A-Za-z0-9_-]+\.(jpg|png)$")]
    private static partial System.Text.RegularExpressions.Regex SafeRelative();
}

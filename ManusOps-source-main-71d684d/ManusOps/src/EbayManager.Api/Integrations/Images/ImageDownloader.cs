using EbayManager.Api.Common.Errors;
using EbayManager.Api.Common.Http;

namespace EbayManager.Api.Integrations.Images;

public class ImageDownloader : IImageDownloader
{
    public const int MaxBytes = 8_000_000;
    public const int MaxRedirects = 3;
    private readonly HttpClient _http;
    private readonly IHostEnvironment _environment;

    public ImageDownloader(HttpClient http, IHostEnvironment environment)
    {
        _http = http;
        _environment = environment;
        _http.Timeout = TimeSpan.FromSeconds(20);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("EbayManagerImageFetcher/1.0");
    }

    public async Task<byte[]> DownloadAsync(string url, CancellationToken cancellationToken)
    {
        var resolveDns = !_environment.IsEnvironment("Testing");
        var current = url;
        for (var hop = 0; hop <= MaxRedirects; hop++)
        {
            if (!UrlSafety.TryValidatePublicHttps(current, resolveDns, out var uri, out var error))
            {
                throw new AppException(400, error, "unsafe_image_url");
            }

            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            var status = (int)response.StatusCode;
            if (status is >= 300 and < 400)
            {
                var location = response.Headers.Location;
                if (location is null)
                {
                    throw new AppException(400, "Redirect ảnh thiếu Location.", "image_download_failed");
                }

                current = location.IsAbsoluteUri ? location.ToString() : new Uri(uri, location).ToString();
                continue;
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new AppException(400, "Không tải được ảnh nguồn.", "image_download_failed");
            }

            var contentType = response.Content.Headers.ContentType?.MediaType ?? string.Empty;
            if (contentType.Length > 0 && !contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            {
                throw new AppException(400, "URL không trả về file ảnh.", "invalid_image_type");
            }

            if (response.Content.Headers.ContentLength > MaxBytes)
            {
                throw new AppException(400, "Ảnh vượt quá 8MB.", "image_too_large");
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var buffer = new MemoryStream();
            var chunk = new byte[8192];
            var total = 0;
            while (true)
            {
                var read = await stream.ReadAsync(chunk, cancellationToken);
                if (read == 0)
                {
                    break;
                }

                total += read;
                if (total > MaxBytes)
                {
                    throw new AppException(400, "Ảnh vượt quá 8MB.", "image_too_large");
                }

                buffer.Write(chunk, 0, read);
            }

            if (buffer.Length == 0)
            {
                throw new AppException(400, "Ảnh rỗng hoặc quá lớn.", "image_too_large");
            }

            return buffer.ToArray();
        }

        throw new AppException(400, "Ảnh redirect quá nhiều lần.", "unsafe_image_url");
    }
}

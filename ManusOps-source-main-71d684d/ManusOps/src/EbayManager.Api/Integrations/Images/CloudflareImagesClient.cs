using System.Net.Http.Headers;
using System.Text.Json;
using EbayManager.Api.Common.Errors;
using Microsoft.Extensions.Options;

namespace EbayManager.Api.Integrations.Images;

public class CloudflareImagesClient : IImageHost
{
    private readonly HttpClient _http;
    private readonly ImageProcessingOptions _options;
    private readonly ILogger<CloudflareImagesClient> _logger;

    public CloudflareImagesClient(
        HttpClient http,
        IOptions<ImageProcessingOptions> options,
        ILogger<CloudflareImagesClient> logger)
    {
        _http = http;
        _options = options.Value;
        _logger = logger;
        _http.Timeout = TimeSpan.FromSeconds(30);
    }

    public async Task<string> UploadJpegAsync(byte[] jpeg, string fileName, CancellationToken cancellationToken)
    {
        if (!_options.CloudflareConfigured)
        {
            throw new AppException(
                400,
                "Chưa cấu hình Cloudflare Images. Điền CLOUDFLARE_ACCOUNT_ID và CLOUDFLARE_IMAGES_TOKEN vào .env. Không gửi token vào chat.",
                "cloudflare_not_configured");
        }

        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(jpeg);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        form.Add(file, "file", fileName);

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"https://api.cloudflare.com/client/v4/accounts/{_options.CloudflareAccountId}/images/v1")
        {
            Content = form
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.CloudflareApiToken);

        using var response = await _http.SendAsync(request, cancellationToken);
        var raw = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning("Cloudflare Images upload failed with {Status}", (int)response.StatusCode);
            throw new AppException(502, "Không upload được ảnh lên Cloudflare.", "cloudflare_upload_failed");
        }

        using var doc = JsonDocument.Parse(raw);
        var result = doc.RootElement.GetProperty("result");
        if (result.TryGetProperty("variants", out var variants) && variants.ValueKind == JsonValueKind.Array)
        {
            foreach (var variant in variants.EnumerateArray())
            {
                var url = variant.GetString();
                if (!string.IsNullOrWhiteSpace(url) && url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    return url;
                }
            }
        }

        var id = result.TryGetProperty("id", out var idEl) ? idEl.GetString() : null;
        if (!string.IsNullOrWhiteSpace(_options.CloudflareDeliveryBase) && !string.IsNullOrWhiteSpace(id))
        {
            return $"{_options.CloudflareDeliveryBase.TrimEnd('/')}/{id}/public";
        }

        throw new AppException(502, "Cloudflare không trả URL ảnh.", "cloudflare_upload_failed");
    }
}

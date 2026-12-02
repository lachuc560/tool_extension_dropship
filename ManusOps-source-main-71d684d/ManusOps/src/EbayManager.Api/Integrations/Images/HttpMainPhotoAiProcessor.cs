using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace EbayManager.Api.Integrations.Images;

public class HttpMainPhotoAiProcessor : IMainPhotoAiProcessor
{
    private readonly HttpClient _http;
    private readonly ImageProcessingOptions _options;
    private readonly ILogger<HttpMainPhotoAiProcessor> _logger;

    public HttpMainPhotoAiProcessor(
        HttpClient http,
        IOptions<ImageProcessingOptions> options,
        ILogger<HttpMainPhotoAiProcessor> logger)
    {
        _http = http;
        _options = options.Value;
        _logger = logger;
        _http.Timeout = TimeSpan.FromSeconds(60);
    }

    public async Task<MainPhotoResult> ProcessAsync(byte[] jpeg, CancellationToken cancellationToken)
    {
        if (!_options.AiConfigured)
        {
            return new MainPhotoResult(jpeg, false);
        }

        var payload = new
        {
            model = _options.AiModel,
            prompt = _options.AiPrompt,
            image = Convert.ToBase64String(jpeg)
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, _options.AiEndpoint)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.AiApiKey);

        using var response = await _http.SendAsync(request, cancellationToken);
        var raw = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning("AI main photo failed with {Status}", (int)response.StatusCode);
            return new MainPhotoResult(jpeg, false);
        }

        using var doc = JsonDocument.Parse(raw);
        if (TryReadBase64Image(doc.RootElement, out var bytes) && bytes.Length > 0)
        {
            return new MainPhotoResult(bytes, true);
        }

        _logger.LogWarning("AI main photo response did not contain an image payload.");
        return new MainPhotoResult(jpeg, false);
    }

    private static bool TryReadBase64Image(JsonElement root, out byte[] bytes)
    {
        bytes = [];
        if (root.TryGetProperty("b64_json", out var direct) && direct.ValueKind == JsonValueKind.String)
        {
            bytes = Convert.FromBase64String(direct.GetString()!);
            return true;
        }

        if (root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array && data.GetArrayLength() > 0)
        {
            var first = data[0];
            if (first.TryGetProperty("b64_json", out var nested) && nested.ValueKind == JsonValueKind.String)
            {
                bytes = Convert.FromBase64String(nested.GetString()!);
                return true;
            }
        }

        if (root.TryGetProperty("image", out var image) && image.ValueKind == JsonValueKind.String)
        {
            var value = image.GetString() ?? string.Empty;
            var comma = value.IndexOf(',');
            bytes = Convert.FromBase64String(comma >= 0 ? value[(comma + 1)..] : value);
            return true;
        }

        return false;
    }
}

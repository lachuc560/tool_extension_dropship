using System.Collections.Concurrent;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Integrations.Images;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Metadata.Profiles.Exif;
using SixLabors.ImageSharp.PixelFormats;

namespace EbayManager.Api.Tests;

public class FakeImageDownloader : IImageDownloader
{
    public bool IncludeExif { get; set; } = true;
    public List<string> Downloaded { get; } = [];
    public HashSet<string> FailUrls { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Task<byte[]> DownloadAsync(string url, CancellationToken cancellationToken)
    {
        Downloaded.Add(url);
        if (FailUrls.Contains(url))
        {
            throw new AppException(400, "Không tải được ảnh nguồn.", "image_download_failed");
        }

        return Task.FromResult(Images.TryGetValue(url, out var bytes) ? bytes : CreateJpeg(includeExif: IncludeExif));
    }

    /// <summary>Ảnh đặt sẵn theo URL (vd. ảnh sản phẩm nền trắng cho mockup).</summary>
    public Dictionary<string, byte[]> Images { get; } = new(StringComparer.OrdinalIgnoreCase);

    public static byte[] CreateJpeg(bool includeExif)
    {
        using var image = new Image<Rgba32>(80, 80, Color.SteelBlue);
        if (includeExif)
        {
            image.Metadata.ExifProfile = new ExifProfile();
            image.Metadata.ExifProfile.SetValue(ExifTag.Software, "AmazonOriginCamera");
        }

        using var stream = new MemoryStream();
        image.Save(stream, new JpegEncoder { Quality = 90 });
        return stream.ToArray();
    }
}

public class FakeImageHost : IImageHost
{
    public ConcurrentDictionary<string, byte[]> Files { get; } = new();

    public Task<string> UploadJpegAsync(byte[] jpeg, string fileName, CancellationToken cancellationToken)
    {
        var id = Guid.NewGuid().ToString("N");
        Files[id] = jpeg;
        return Task.FromResult($"https://imagedelivery.net/testacct/{id}/public");
    }
}

public class FakeMainPhotoAiProcessor : IMainPhotoAiProcessor
{
    public int Calls { get; private set; }

    public Task<MainPhotoResult> ProcessAsync(byte[] jpeg, CancellationToken cancellationToken)
    {
        Calls++;
        using var image = new Image<Rgba32>(90, 90, Color.White);
        using var stream = new MemoryStream();
        image.SaveAsJpeg(stream);
        return Task.FromResult(new MainPhotoResult(stream.ToArray(), true));
    }
}

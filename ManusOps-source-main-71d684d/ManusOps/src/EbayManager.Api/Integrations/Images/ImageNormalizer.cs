using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Processing;

namespace EbayManager.Api.Integrations.Images;

public class ImageNormalizer
{
    public const int MaxPixels = 40_000_000;

    public byte[] ToCleanJpeg(byte[] input)
    {
        using var probe = new MemoryStream(input);
        var info = Image.Identify(SafeImageFormats.Decoder, probe);
        if (info is null)
        {
            throw new InvalidOperationException("Không đọc được header ảnh.");
        }

        if ((long)info.Width * info.Height > MaxPixels)
        {
            throw new InvalidOperationException("Ảnh quá lớn về số pixel.");
        }

        probe.Position = 0;
        using var image = Image.Load(SafeImageFormats.Decoder, probe);
        image.Mutate(ctx =>
        {
            ctx.AutoOrient();
            if (image.Width > 1600 || image.Height > 1600)
            {
                ctx.Resize(new ResizeOptions
                {
                    Mode = ResizeMode.Max,
                    Size = new Size(1600, 1600)
                });
            }
        });
        image.Metadata.ExifProfile = null;
        image.Metadata.IccProfile = null;
        image.Metadata.IptcProfile = null;
        image.Metadata.XmpProfile = null;

        using var output = new MemoryStream();
        image.Save(output, new JpegEncoder { Quality = 88 });
        return output.ToArray();
    }

    public bool HasExif(byte[] jpeg)
    {
        if (jpeg.Length < 12 || jpeg[0] != 0xFF || jpeg[1] != 0xD8)
        {
            return false;
        }

        // APP1 EXIF marker is FF E1
        for (var i = 2; i < Math.Min(jpeg.Length - 10, 400); i++)
        {
            if (jpeg[i] == 0xFF && jpeg[i + 1] == 0xE1)
            {
                return true;
            }
        }

        return false;
    }
}

using EbayManager.Api.Common.Errors;
using EbayManager.Api.Features.AiStudio;
using EbayManager.Api.Integrations.Images;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Formats.Bmp;
using SixLabors.ImageSharp.Formats.Gif;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Formats.Tga;
using SixLabors.ImageSharp.Formats.Tiff;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.PixelFormats;

namespace EbayManager.Api.Tests;

/// <summary>Chỉ giải mã PNG / JPEG / WebP: TIFF, BMP, GIF, TGA (bộ giải mã ImageSharp 3.1.x còn lỗi chưa vá) bị từ chối ở ảnh mockup lẫn ảnh nhà cung cấp.</summary>
public class SafeImageFormatsTests
{
    private static byte[] Encode(string format, int frames = 1)
    {
        IImageEncoder encoder = format switch
        {
            "png" => new PngEncoder(),
            "jpeg" => new JpegEncoder(),
            "webp" => new WebpEncoder(),
            "tiff" => new TiffEncoder(),
            "bmp" => new BmpEncoder(),
            "gif" => new GifEncoder(),
            "tga" => new TgaEncoder(),
            _ => throw new ArgumentOutOfRangeException(nameof(format))
        };
        using var image = new Image<Rgba32>(40, 30, Color.White);
        for (var i = 1; i < frames; i++) image.Frames.AddFrame(image.Frames.RootFrame);
        using var output = new MemoryStream();
        image.Save(output, encoder);
        return output.ToArray();
    }

    [Theory]
    [InlineData("tiff")]
    [InlineData("bmp")]
    [InlineData("gif")]
    [InlineData("tga")]
    public void Formats_outside_png_jpeg_webp_are_rejected(string format)
    {
        var bytes = Encode(format);
        Assert.Equal(40, Image.Identify(bytes).Width); // ảnh hợp lệ với bộ giải mã mặc định

        var ex = Assert.Throws<AppException>(() => MockupImages.CleanAsset(bytes));
        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("invalid_image", ex.ErrorCode);
        Assert.Throws<AppException>(() => MockupImages.Cutout(bytes));
        Assert.Throws<UnknownImageFormatException>(() => new ImageNormalizer().ToCleanJpeg(bytes));
    }

    [Theory]
    [InlineData("png")]
    [InlineData("jpeg")]
    [InlineData("webp")]
    public void Png_jpeg_webp_still_decode(string format)
    {
        var bytes = Encode(format);

        var (png, width, height) = MockupImages.CleanAsset(bytes);
        Assert.Equal((40, 30), (width, height));
        Assert.Equal(0x89, png[0]);
        var jpeg = new ImageNormalizer().ToCleanJpeg(bytes);
        Assert.Equal(new byte[] { 0xFF, 0xD8 }, jpeg[..2]);
    }

    [Fact]
    public void Animated_image_decodes_only_first_frame()
    {
        var animated = Encode("png", frames: 3);
        using (var all = Image.Load(animated)) Assert.Equal(3, all.Frames.Count);

        using var image = Image.Load<Rgba32>(SafeImageFormats.Decoder, animated);
        Assert.Single(image.Frames);
    }
}

using EbayManager.Api.Common.Errors;
using EbayManager.Api.Integrations.Images;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace EbayManager.Api.Features.AiStudio;

/// <summary>Xử lý ảnh cho mockup: cắt viền trắng ảnh sản phẩm, làm sạch ảnh tải lên / ảnh đã dựng (đọc lại bằng ImageSharp, bỏ metadata).</summary>
public static class MockupImages
{
    public const int MaxPixels = 25_000_000; // khoảng 100 MB RGBA khi giải mã: đủ cho ảnh nhà cung cấp, chặn ảnh khai kích thước khổng lồ
    public const int MaxSide = 1600;

    /// <summary>
    /// Ảnh sản phẩm → PNG đã cắt viền nền (trắng gần như tuyệt đối hoặc trong suốt), tối đa 1600 px. WhiteBackground: bốn góc là nền trắng / trong —
    /// ảnh gốc nền khác (ảnh chụp, nền màu) thì giao diện cảnh báo "kết quả có thể xấu".
    /// </summary>
    public static (byte[] Png, bool WhiteBackground) Cutout(byte[] input)
    {
        using var image = Load(input);
        image.Mutate(x => x.AutoOrient());
        if (image.Width > MaxSide || image.Height > MaxSide) image.Mutate(x => x.Resize(new ResizeOptions { Mode = ResizeMode.Max, Size = new Size(MaxSide, MaxSide) }));

        int minX = image.Width, minY = image.Height, maxX = -1, maxY = -1, cornerBackground = 0, cornerTotal = 0;
        var corner = Math.Max(4, Math.Min(image.Width, image.Height) / 40);
        image.ProcessPixelRows(rows =>
        {
            for (var y = 0; y < rows.Height; y++)
            {
                var row = rows.GetRowSpan(y);
                for (var x = 0; x < row.Length; x++)
                {
                    var background = IsBackground(row[x]);
                    if ((x < corner || x >= row.Length - corner) && (y < corner || y >= rows.Height - corner))
                    {
                        cornerTotal++;
                        if (background) cornerBackground++;
                    }

                    if (background) continue;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
        });

        if (maxX >= 0)
        {
            const int margin = 4;
            var left = Math.Max(0, minX - margin);
            var top = Math.Max(0, minY - margin);
            var rect = new Rectangle(left, top, Math.Min(image.Width, maxX + margin + 1) - left, Math.Min(image.Height, maxY + margin + 1) - top);
            if (rect.Width < image.Width || rect.Height < image.Height) image.Mutate(x => x.Crop(rect));
        }

        StripMetadata(image);
        using var output = new MemoryStream();
        image.Save(output, new PngEncoder { CompressionLevel = PngCompressionLevel.BestSpeed });
        return (output.ToArray(), cornerTotal > 0 && cornerBackground >= cornerTotal * 0.9);
    }

    /// <summary>Ảnh thư viện (logo, badge, PNG từ Canva): PNG / JPEG / WebP thật, ≤ 1600 px, đọc lại thành PNG (giữ nền trong).</summary>
    public static (byte[] Png, int Width, int Height) CleanAsset(byte[] input)
    {
        using var image = Load(input);
        image.Mutate(x => x.AutoOrient());
        if (image.Width > MaxSide || image.Height > MaxSide) image.Mutate(x => x.Resize(new ResizeOptions { Mode = ResizeMode.Max, Size = new Size(MaxSide, MaxSide) }));
        StripMetadata(image);
        using var output = new MemoryStream();
        image.Save(output, new PngEncoder());
        return (output.ToArray(), image.Width, image.Height);
    }

    /// <summary>Ảnh mockup trình duyệt dựng: phải đúng 1600×1600; ghi lại JPEG chất lượng 90, không metadata (nền trắng thay chỗ trong suốt).</summary>
    public static byte[] CleanMockup(byte[] input)
    {
        // Kiểm kích thước từ header trước khi giải mã (không giải mã ảnh khai to).
        if (Identify(input) is not { Width: MaxSide, Height: MaxSide }) throw Invalid($"Ảnh dựng phải đúng {MaxSide}×{MaxSide} px.");
        using var image = Load(input);
        return Jpeg(image, 90);
    }

    /// <summary>Ảnh thu nhỏ của template (trình duyệt xuất): ≤ 600 px, JPEG.</summary>
    public static byte[] CleanThumbnail(byte[] input)
    {
        if (Identify(input) is not { Width: <= 2000, Height: <= 2000 }) throw Invalid("Ảnh thu nhỏ quá lớn.");
        using var image = Load(input);
        if (image.Width > 600 || image.Height > 600) image.Mutate(x => x.Resize(new ResizeOptions { Mode = ResizeMode.Max, Size = new Size(600, 600) }));
        return Jpeg(image, 85);
    }

    private static byte[] Jpeg(Image<Rgba32> image, int quality)
    {
        image.Mutate(x => x.BackgroundColor(Color.White));
        StripMetadata(image);
        using var output = new MemoryStream();
        image.Save(output, new JpegEncoder { Quality = quality });
        return output.ToArray();
    }

    private static ImageInfo Identify(byte[] input)
    {
        try
        {
            return Image.Identify(SafeImageFormats.Decoder, input);
        }
        catch (Exception ex) when (ex is UnknownImageFormatException or InvalidImageContentException or NotSupportedException)
        {
            throw Invalid("Tệp không phải ảnh PNG / JPEG / WebP đọc được.");
        }
    }

    private static Image<Rgba32> Load(byte[] input)
    {
        try
        {
            var info = Image.Identify(SafeImageFormats.Decoder, input);
            if ((long)info.Width * info.Height > MaxPixels) throw Invalid("Ảnh quá lớn về số pixel.");
            return Image.Load<Rgba32>(SafeImageFormats.Decoder, input);
        }
        catch (AppException)
        {
            throw;
        }
        catch (Exception ex) when (ex is UnknownImageFormatException or InvalidImageContentException or NotSupportedException)
        {
            throw Invalid("Tệp không phải ảnh PNG / JPEG / WebP đọc được.");
        }
    }

    private static bool IsBackground(Rgba32 p) => p.A < 16 || (p.R > 240 && p.G > 240 && p.B > 240);

    private static void StripMetadata(Image image)
    {
        image.Metadata.ExifProfile = null;
        image.Metadata.IccProfile = null;
        image.Metadata.IptcProfile = null;
        image.Metadata.XmpProfile = null;
    }

    private static AppException Invalid(string message) => new(400, message, "invalid_image");
}

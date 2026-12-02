using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Formats.Webp;

namespace EbayManager.Api.Integrations.Images;

/// <summary>
/// Mọi chỗ giải mã ảnh người dùng / nhà cung cấp dùng tùy chọn này: chỉ PNG / JPEG / WebP. Configuration.Default của ImageSharp còn nhận
/// TIFF, BMP, GIF, TGA, PBM, QOI, ICO… — bộ giải mã TIFF 3.1.x có lỗi ghi tràn bộ nhớ chưa vá (GHSA-jj3q-cwqj-842r, GHSA-v76p-62qx-wwq2,
/// GHSA-wmxv-xphr-5c9g); bản vá (3.2 / 4.x) đòi khóa Six Labors lúc build Release. Chỉ giải mã khung đầu: ảnh động nhiều khung không vượt
/// được trần số pixel (trần chỉ tính một khung).
/// </summary>
public static class SafeImageFormats
{
    public static readonly DecoderOptions Decoder = new()
    {
        Configuration = new Configuration(new PngConfigurationModule(), new JpegConfigurationModule(), new WebpConfigurationModule()),
        MaxFrames = 1
    };
}

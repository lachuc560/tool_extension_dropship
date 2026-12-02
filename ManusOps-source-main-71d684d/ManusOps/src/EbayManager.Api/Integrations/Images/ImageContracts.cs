namespace EbayManager.Api.Integrations.Images;

public interface IImageDownloader
{
    Task<byte[]> DownloadAsync(string url, CancellationToken cancellationToken);
}

public interface IImageHost
{
    Task<string> UploadJpegAsync(byte[] jpeg, string fileName, CancellationToken cancellationToken);
}

public sealed record MainPhotoResult(byte[] Bytes, bool UsedAi);

public interface IMainPhotoAiProcessor
{
    Task<MainPhotoResult> ProcessAsync(byte[] jpeg, CancellationToken cancellationToken);
}

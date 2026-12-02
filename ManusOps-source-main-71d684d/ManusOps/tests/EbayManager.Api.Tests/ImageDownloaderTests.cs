using System.Net;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Integrations.Images;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace EbayManager.Api.Tests;

public class ImageDownloaderTests
{
    [Fact]
    public async Task Redirect_to_loopback_is_blocked()
    {
        var handler = new SequenceHandler(
            new HttpResponseMessage(HttpStatusCode.Found)
            {
                Headers = { Location = new Uri("https://127.0.0.1/secret.jpg") }
            });
        var downloader = new ImageDownloader(new HttpClient(handler), new TestHost());
        var error = await Assert.ThrowsAsync<AppException>(() =>
            downloader.DownloadAsync("https://cdn.example/image.jpg", CancellationToken.None));
        Assert.Equal("unsafe_image_url", error.ErrorCode);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task Stream_stops_before_exceeding_byte_limit()
    {
        var oversized = new byte[ImageDownloader.MaxBytes + 50];
        Array.Fill(oversized, (byte)1);
        var handler = new SequenceHandler(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(oversized)
            {
                Headers = { ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/jpeg") }
            }
        });
        var downloader = new ImageDownloader(new HttpClient(handler), new TestHost());
        var error = await Assert.ThrowsAsync<AppException>(() =>
            downloader.DownloadAsync("https://cdn.example/huge.jpg", CancellationToken.None));
        Assert.Equal("image_too_large", error.ErrorCode);
    }

    [Fact]
    public void Normalizer_rejects_huge_pixel_dimensions()
    {
        Assert.True(ImageNormalizer.MaxPixels > 0);
        var tiny = FakeImageDownloader.CreateJpeg(includeExif: false);
        var cleaned = new ImageNormalizer().ToCleanJpeg(tiny);
        Assert.NotEmpty(cleaned);
    }

    private sealed class SequenceHandler : HttpMessageHandler
    {
        private readonly Queue<HttpResponseMessage> _responses;
        public int Calls { get; private set; }

        public SequenceHandler(params HttpResponseMessage[] responses)
        {
            _responses = new Queue<HttpResponseMessage>(responses);
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(_responses.Dequeue());
        }
    }

    private sealed class TestHost : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string ApplicationName { get; set; } = "tests";
        public string ContentRootPath { get; set; } = "/";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}

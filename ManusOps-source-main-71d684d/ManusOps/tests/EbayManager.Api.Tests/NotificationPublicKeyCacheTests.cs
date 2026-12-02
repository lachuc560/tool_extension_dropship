using System.Net;
using System.Text.Json;
using EbayManager.Api.Integrations.Ebay;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EbayManager.Api.Tests;

/// <summary>
/// Khoá công khai eBay phải được cache và KHÔNG bị hủy theo request.
/// eBay ngắt kết nối rất sớm khi gửi notification — nếu truyền CancellationToken của
/// request xuống lệnh gọi HTTP thì khoá không bao giờ nạp được, endpoint trả 412 vĩnh viễn.
/// </summary>
public class NotificationPublicKeyCacheTests
{
    private sealed class CountingHandler : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public string KeyValue { get; set; } = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE";

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            cancellationToken.ThrowIfCancellationRequested();
            var json = JsonSerializer.Serialize(new { key = KeyValue });
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json)
            });
        }
    }

    private sealed class StubAuthClient : IEbayAuthClient
    {
        public int TokenCalls { get; private set; }

        public Task<EbayTokenSet> ExchangeAuthorizationCodeAsync(string code, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<EbayTokenSet> RefreshAsync(string refreshToken, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<EbaySellerIdentity> GetSellerIdentityAsync(string accessToken, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<string> GetApplicationTokenAsync(CancellationToken cancellationToken)
        {
            TokenCalls++;
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult("app-token");
        }
    }

    private static EbayNotificationPublicKeyClient Build(CountingHandler handler, StubAuthClient auth) =>
        new(
            new HttpClient(handler),
            auth,
            Options.Create(new EbayAuthOptions { Environment = "Sandbox" }),
            NullLogger<EbayNotificationPublicKeyClient>.Instance);

    [Fact]
    public async Task Second_call_for_same_kid_comes_from_cache_without_http()
    {
        EbayNotificationPublicKeyClient.ClearCache();
        var handler = new CountingHandler();
        var auth = new StubAuthClient();
        var client = Build(handler, auth);
        var kid = $"kid-{Guid.NewGuid():N}";

        var first = await client.GetPublicKeyPemAsync(kid, CancellationToken.None);
        var second = await client.GetPublicKeyPemAsync(kid, CancellationToken.None);

        Assert.NotNull(first);
        Assert.Equal(first, second);
        Assert.Equal(1, handler.Calls);
        Assert.Equal(1, auth.TokenCalls);
    }

    [Fact]
    public async Task Request_cancellation_does_not_abort_the_key_fetch()
    {
        EbayNotificationPublicKeyClient.ClearCache();
        var handler = new CountingHandler();
        var auth = new StubAuthClient();
        var client = Build(handler, auth);
        var kid = $"kid-{Guid.NewGuid():N}";

        // Mô phỏng eBay ngắt kết nối: token của request đã cancelled ngay từ đầu.
        using var aborted = new CancellationTokenSource();
        await aborted.CancelAsync();

        var pem = await client.GetPublicKeyPemAsync(kid, aborted.Token);

        Assert.NotNull(pem);
        Assert.Contains("BEGIN PUBLIC KEY", pem);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task Kid_rỗng_trả_null_và_không_gọi_ebay()
    {
        EbayNotificationPublicKeyClient.ClearCache();
        var handler = new CountingHandler();
        var auth = new StubAuthClient();
        var client = Build(handler, auth);

        Assert.Null(await client.GetPublicKeyPemAsync("", CancellationToken.None));
        Assert.Equal(0, handler.Calls);
    }
}

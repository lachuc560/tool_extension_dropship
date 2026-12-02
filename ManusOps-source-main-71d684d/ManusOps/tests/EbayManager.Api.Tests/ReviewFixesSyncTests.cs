using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Common.Logging;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Inbox;
using EbayManager.Api.Integrations.Ebay;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

public class ReviewFixesSyncTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public ReviewFixesSyncTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public void Redactor_hides_token_values_not_only_key_names()
    {
        var raw = "{\"access_token\":\"v^1.1#i^1#p^3#SECRET-A\",\"refresh_token\":\"v^1.1#i^1#r^1#SECRET-B\",\"expires_in\":7200} Authorization: Bearer v^1.1#i^1#f^0#SECRET-C";
        var safe = SensitiveDataRedactor.Redact(raw);
        Assert.DoesNotContain("SECRET-A", safe);
        Assert.DoesNotContain("SECRET-B", safe);
        Assert.DoesNotContain("SECRET-C", safe);
        Assert.Contains("[REDACTED]", safe);
        Assert.Contains("expires_in", safe);
    }

    [Theory]
    [InlineData("EBAY_US", "0")]
    [InlineData("ebay_gb", "3")]
    [InlineData("EBAY_DE", "77")]
    [InlineData("", "0")]
    public void Category_tree_follows_marketplace(string marketplace, string tree)
    {
        Assert.Equal(tree, EbaySellClient.CategoryTreeId(marketplace));
    }

    [Fact]
    public async Task Transient_token_failure_returns_503_and_keeps_store_active()
    {
        var (client, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var account = await db.EbayAccounts.FirstAsync(a => a.Id == accountId);
            account.AccessTokenExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-5);
            await db.SaveChangesAsync();
        }

        _factory.FakeEbay.TransientFailure = true;
        try
        {
            var refresh = await client.PostAsync($"/api/ebay-accounts/{accountId}/refresh", null);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, refresh.StatusCode);
            var body = await refresh.Content.ReadAsStringAsync();
            Assert.Contains("ebay_temporarily_unavailable", body);
        }
        finally
        {
            _factory.FakeEbay.TransientFailure = false;
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var account = await db.EbayAccounts.AsNoTracking().FirstAsync(a => a.Id == accountId);
            Assert.Equal(EbayAccountStatus.Active, account.Status);
        }
    }

    [Fact]
    public async Task Publish_job_marks_transient_ebay_failure_retryable_and_keeps_detail()
    {
        var (client, _, productId, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var listingId = await TestAuth.CreateDraftAsync(client, productId, accountId);
        (await client.PostAsync($"/api/listings/{listingId}/publish", null)).EnsureSuccessStatusCode();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var account = await db.EbayAccounts.FirstAsync(a => a.Id == accountId);
            account.AccessTokenExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-5);
            await db.SaveChangesAsync();
        }

        _factory.FakeEbay.TransientFailure = true;
        try
        {
            await Assert.ThrowsAsync<AppException>(() => TestAuth.RunPublishJobAsync(_factory, listingId));
        }
        finally
        {
            _factory.FakeEbay.TransientFailure = false;
        }

        using var verify = _factory.Services.CreateScope();
        var verifyDb = verify.ServiceProvider.GetRequiredService<AppDbContext>();
        var listing = await verifyDb.Listings.AsNoTracking().FirstAsync(l => l.Id == listingId);
        Assert.Equal(ListingStatus.Failed, listing.Status);
        Assert.True(listing.LastErrorRetryable);
        Assert.Equal("ebay_temporarily_unavailable", listing.LastErrorCode);
        Assert.Contains("eBay tạm thời", listing.LastError);
    }

    [Fact]
    public async Task Webhook_for_unknown_recipient_is_recorded_as_unprocessed()
    {
        await TestAuth.SeedListingContextAsync(_factory);
        var eventId = $"evt-{Guid.NewGuid():N}";
        using (var scope = _factory.Services.CreateScope())
        {
            var inbox = scope.ServiceProvider.GetRequiredService<InboxService>();
            var accepted = await inbox.IngestWebhookAsync(new EbayInboxNotification
            {
                NotificationId = eventId,
                Topic = "MESSAGE",
                MessageId = $"m-{Guid.NewGuid():N}",
                ConversationId = $"c-{Guid.NewGuid():N}",
                MessageBody = "hello",
                SenderUserName = "buyer-x",
                RecipientUserName = $"no-such-store-{Guid.NewGuid():N}"
            }, CancellationToken.None);
            Assert.True(accepted);
        }

        using var verify = _factory.Services.CreateScope();
        var db = verify.ServiceProvider.GetRequiredService<AppDbContext>();
        var stored = await db.WebhookEvents.AsNoTracking().FirstAsync(e => e.EventId == eventId);
        Assert.False(stored.Processed);
    }

    [Fact]
    public async Task Import_rejects_fields_longer_than_database_limits_with_400()
    {
        var (client, apiKey) = await ImportClientAsync();
        client.DefaultRequestHeaders.Remove("Authorization");
        client.DefaultRequestHeaders.Add("X-Api-Key", apiKey);
        var response = await client.PostAsJsonAsync("/api/source-products/import", new
        {
            source = "Walmart",
            sourceProductId = new string('9', 130),
            sourceUrl = "https://www.walmart.com/ip/test/123456789",
            title = new string('T', 600),
            price = 12.99m,
            currency = "USD",
            images = new[] { "https://i5.walmartimages.com/asr/bowl.jpg" },
            channel = "Dropship"
        });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("sourceProductId", body);
        Assert.Contains("title", body);
    }

    private async Task<(HttpClient Client, string ApiKey)> ImportClientAsync()
    {
        var (client, teamId, _, _) = await TestAuth.SeedListingContextAsync(_factory);
        var keyResponse = await client.PostAsJsonAsync("/api/api-keys", new { teamId, name = "review" });
        keyResponse.EnsureSuccessStatusCode();
        var key = (await keyResponse.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json)).GetProperty("apiKey").GetString()!;
        return (client, key);
    }
}

public class ReviewFixesOAuthTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public ReviewFixesOAuthTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Callback_requires_the_browser_cookie_set_when_connect_started()
    {
        var (admin, teamId, _, _) = await TestAuth.SeedListingContextAsync(_factory);
        var connect = await admin.PostAsJsonAsync("/api/ebay-accounts/connect", new { teamId });
        connect.EnsureSuccessStatusCode();
        var url = (await connect.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json)).GetProperty("authorizationUrl").GetString()!;
        var state = System.Web.HttpUtility.ParseQueryString(new Uri(url).Query)["state"]!;
        var setCookie = connect.Headers.GetValues("Set-Cookie").First(c => c.StartsWith("emk_oauth_nonce=", StringComparison.Ordinal));
        var cookiePair = setCookie.Split(';')[0];

        // Trình duyệt khác (không có cookie) → bị từ chối, state đã bị tiêu thụ
        var stranger = _factory.CreateClient(new() { AllowAutoRedirect = false });
        var rejected = await stranger.GetAsync($"/api/integrations/ebay/oauth/callback?code=ok-code&state={state}");
        Assert.Equal(HttpStatusCode.Redirect, rejected.StatusCode);
        Assert.Contains("error=", rejected.Headers.Location?.ToString());
        Assert.DoesNotContain("connected=1", rejected.Headers.Location?.ToString());

        // Cùng trình duyệt (có cookie) với state mới → thành công
        var connect2 = await admin.PostAsJsonAsync("/api/ebay-accounts/connect", new { teamId });
        var url2 = (await connect2.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json)).GetProperty("authorizationUrl").GetString()!;
        var state2 = System.Web.HttpUtility.ParseQueryString(new Uri(url2).Query)["state"]!;
        var cookiePair2 = connect2.Headers.GetValues("Set-Cookie").First(c => c.StartsWith("emk_oauth_nonce=", StringComparison.Ordinal)).Split(';')[0];
        var sameBrowser = _factory.CreateClient(new() { AllowAutoRedirect = false });
        var request = new HttpRequestMessage(HttpMethod.Get, $"/api/integrations/ebay/oauth/callback?code=ok-code&state={state2}");
        request.Headers.Add("Cookie", cookiePair2);
        var accepted = await sameBrowser.SendAsync(request);
        Assert.Equal(HttpStatusCode.Redirect, accepted.StatusCode);
        Assert.Contains("connected=1", accepted.Headers.Location?.ToString());
        _ = cookiePair;
    }
}

/// <summary>
/// Lớp riêng vì dùng fixture riêng: test này gắn một cửa hàng eBay vào DB dùng chung của lớp,
/// nếu để chung với ReviewFixesOAuthTests thì hai test tranh nhau cùng một EbayUserId.
/// </summary>
public class EbayConnectCrossBrowserTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public EbayConnectCrossBrowserTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Cross_browser_link_completes_without_the_cookie_and_is_audited()
    {
        // Người vận hành giữ nhiều tài khoản eBay ở nhiều hồ sơ Chrome nên phải mở liên kết ở hồ sơ khác.
        var (admin, teamId, _, _) = await TestAuth.SeedListingContextAsync(_factory);
        var connect = await admin.PostAsJsonAsync("/api/ebay-accounts/connect", new { teamId, allowOtherBrowser = true });
        connect.EnsureSuccessStatusCode();
        var body = await connect.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json);
        Assert.True(body.GetProperty("allowOtherBrowser").GetBoolean());
        Assert.True(body.GetProperty("expiresInMinutes").GetInt32() >= 10);

        // Không đặt cookie nonce khi đã cho phép hồ sơ khác.
        Assert.DoesNotContain(
            connect.Headers.TryGetValues("Set-Cookie", out var cookies) ? cookies : [],
            c => c.StartsWith("emk_oauth_nonce=", StringComparison.Ordinal));

        var url = body.GetProperty("authorizationUrl").GetString()!;
        var state = System.Web.HttpUtility.ParseQueryString(new Uri(url).Query)["state"]!;

        // Trình duyệt/hồ sơ khác, không có cookie → vẫn hoàn tất được.
        var otherProfile = _factory.CreateClient(new() { AllowAutoRedirect = false });
        var accepted = await otherProfile.GetAsync($"/api/integrations/ebay/oauth/callback?code=ok-code&state={state}");
        Assert.Equal(HttpStatusCode.Redirect, accepted.StatusCode);
        Assert.Contains("connected=1", accepted.Headers.Location?.ToString());

        // Lựa chọn nới lỏng phải để lại dấu vết trong nhật ký hệ thống.
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Contains(db.AuditLogs.ToList(), log => log.Action == "ebay.connect-link.cross-browser");
    }
}

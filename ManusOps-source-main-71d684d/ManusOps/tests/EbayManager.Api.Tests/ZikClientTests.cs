using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using EbayManager.Api.Integrations.Zik;

namespace EbayManager.Api.Tests;

/// <summary>Trending ZIK phần 1: ZikClient đăng nhập / giữ phiên / đọc dữ liệu kiểu chịu lỗi (hợp đồng API chụp 2026-10-10).</summary>
public class ZikClientTests
{
    private readonly FakeTime _time = new();
    private readonly InMemoryZikSessionStore _store = new();

    private static HttpResponseMessage NotFound() => new(HttpStatusCode.NotFound);

    [Fact]
    public async Task Not_configured_throws_without_any_request()
    {
        var handler = new FakeZikHandler(_ => NotFound());
        var client = ZikTestKit.Client(handler, _store, _time, configured: false);

        Assert.False(client.IsConfigured);
        var error = await Assert.ThrowsAsync<ZikException>(() => client.GetLimitsAsync("AutoPilot", CancellationToken.None));
        Assert.Equal("not_configured", error.Code);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task First_call_logs_in_then_sends_bearer_cookie_and_origin()
    {
        var token = ZikTestKit.Jwt(_time.Now.AddHours(5));
        var handler = new FakeZikHandler(r => r.Path switch
        {
            "auth/login" => ZikTestKit.Json(ZikTestKit.LoginOk(token), HttpStatusCode.OK, "refresh_token=abc123; Path=/; HttpOnly; Secure", "zik_sid=s1; Path=/"),
            "user/limits?tool=AutoPilot" => ZikTestKit.Json(ZikTestKit.Fixture("limits.json")),
            _ => NotFound()
        });
        var client = ZikTestKit.Client(handler, _store, _time);

        var limits = await client.GetLimitsAsync("AutoPilot", CancellationToken.None);

        Assert.Equal(new ZikLimits(9, 10, false), limits);
        var login = handler.Requests[0];
        Assert.Equal(HttpMethod.Post, login.Method);
        using (var body = JsonDocument.Parse(login.Body!))
        {
            Assert.Equal(ZikTestKit.Email, body.RootElement.GetProperty("email").GetString());
            Assert.Equal(ZikTestKit.Password, body.RootElement.GetProperty("password").GetString());
            Assert.Equal(JsonValueKind.Null, body.RootElement.GetProperty("sessionID").ValueKind);
            Assert.False(body.RootElement.GetProperty("zuda").GetBoolean());
        }
        var data = handler.Requests[1];
        Assert.Equal($"Bearer {token}", data.Authorization);
        Assert.Contains("refresh_token=abc123", data.Cookie);
        Assert.Contains("zik_sid=s1", data.Cookie);
        Assert.Equal("https://app.zikanalytics.com", data.Origin);
        Assert.Equal(token, _store.Session.AccessToken);
        Assert.Equal(_time.Now.AddHours(5).ToUnixTimeSeconds(), _store.Session.AccessTokenExpiresAt!.Value.ToUnixTimeSeconds());
        Assert.Equal("abc123", _store.Session.Cookies["refresh_token"]);
        Assert.Equal(_time.Now, _store.Session.LastLoginAt);
    }

    [Fact]
    public async Task Expired_token_is_refreshed_with_cookie_without_logging_in()
    {
        var fresh = ZikTestKit.Jwt(_time.Now.AddHours(4), "fresh");
        _store.Session = new ZikSession(ZikTestKit.Jwt(_time.Now.AddMinutes(-1), "old"), _time.Now.AddMinutes(-1),
            new Dictionary<string, string> { ["refresh_token"] = "r1" }, _time.Now.AddHours(-6), false);
        var handler = new FakeZikHandler(r => r.Path switch
        {
            "auth/refresh" => ZikTestKit.Json(ZikTestKit.RefreshOk(fresh)),
            "user/limits?tool=AutoPilot" => ZikTestKit.Json(ZikTestKit.Fixture("limits.json")),
            _ => NotFound()
        });

        await ZikTestKit.Client(handler, _store, _time).GetLimitsAsync("AutoPilot", CancellationToken.None);

        Assert.Equal(0, handler.Count("auth/login"));
        Assert.Contains("refresh_token=r1", handler.Requests[0].Cookie);
        Assert.Equal($"Bearer {fresh}", handler.Requests[1].Authorization);
        Assert.Equal(fresh, _store.Session.AccessToken);
    }

    [Fact]
    public async Task Refresh_that_returns_the_same_expired_token_falls_back_to_login()
    {
        // ZIK thật (2026-10-10): auth/refresh trả lại đúng token đang có, không gia hạn.
        var expired = ZikTestKit.Jwt(_time.Now.AddMinutes(-3), "old");
        var fresh = ZikTestKit.Jwt(_time.Now.AddHours(5), "new");
        _store.Session = new ZikSession(expired, _time.Now.AddMinutes(-3), new Dictionary<string, string> { ["refresh_token"] = "r1" }, _time.Now.AddHours(-6), false);
        var handler = new FakeZikHandler(r => r.Path switch
        {
            "auth/refresh" => ZikTestKit.Json(ZikTestKit.RefreshOk(expired)),
            "auth/login" => ZikTestKit.Json(ZikTestKit.LoginOk(fresh)),
            "user/limits?tool=AutoPilot" => ZikTestKit.Json(ZikTestKit.Fixture("limits.json")),
            _ => NotFound()
        });

        await ZikTestKit.Client(handler, _store, _time).GetLimitsAsync("AutoPilot", CancellationToken.None);

        Assert.Equal(1, handler.Count("auth/login"));
        Assert.Equal($"Bearer {fresh}", handler.Requests[^1].Authorization);
    }

    [Fact]
    public async Task Refresh_returning_non_json_falls_back_to_login_instead_of_sticking()
    {
        var fresh = ZikTestKit.Jwt(_time.Now.AddHours(5), "new");
        _store.Session = new ZikSession(ZikTestKit.Jwt(_time.Now.AddMinutes(-1), "old"), _time.Now.AddMinutes(-1),
            new Dictionary<string, string> { ["refresh_token"] = "r1" }, _time.Now.AddHours(-6), false);
        var handler = new FakeZikHandler(r => r.Path switch
        {
            "auth/refresh" => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>maintenance</html>", System.Text.Encoding.UTF8, "text/html") },
            "auth/login" => ZikTestKit.Json(ZikTestKit.LoginOk(fresh)),
            "user/limits?tool=AutoPilot" => ZikTestKit.Json(ZikTestKit.Fixture("limits.json")),
            _ => NotFound()
        });

        var limits = await ZikTestKit.Client(handler, _store, _time).GetLimitsAsync("AutoPilot", CancellationToken.None);

        Assert.Equal(9, limits.ScansLeft);
        Assert.Equal(1, handler.Count("auth/login"));
    }

    [Fact]
    public async Task Login_inside_cooldown_is_refused_without_network()
    {
        _store.Session = ZikSession.Empty with { LastLoginAt = _time.Now.AddMinutes(-20) };
        var handler = new FakeZikHandler(_ => NotFound());

        var error = await Assert.ThrowsAsync<ZikException>(() => ZikTestKit.Client(handler, _store, _time).GetLimitsAsync("AutoPilot", CancellationToken.None));

        Assert.Equal("login_cooldown", error.Code);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Unauthorized_live_token_means_someone_logged_in_elsewhere_so_server_yields_instead_of_relogin()
    {
        // ZIK chỉ giữ một phiên (thử 2026-10-11): token còn hạn bị từ chối = Minsu vừa đăng nhập trên trình duyệt.
        var revoked = ZikTestKit.Jwt(_time.Now.AddHours(2), "revoked");
        var fresh = ZikTestKit.Jwt(_time.Now.AddHours(8), "new");
        _store.Session = new ZikSession(revoked, _time.Now.AddHours(2), new Dictionary<string, string> { ["refresh_token"] = "r1" }, _time.Now.AddHours(-3), false);
        var handler = new FakeZikHandler(r => r.Path switch
        {
            "user/limits?tool=AutoPilot" when r.Authorization == $"Bearer {revoked}" => new HttpResponseMessage(HttpStatusCode.Unauthorized),
            "user/limits?tool=AutoPilot" => ZikTestKit.Json(ZikTestKit.Fixture("limits.json")),
            "auth/login" => ZikTestKit.Json(ZikTestKit.LoginOk(fresh)),
            _ => NotFound()
        });
        var client = ZikTestKit.Client(handler, _store, _time);

        var taken = await Assert.ThrowsAsync<ZikException>(() => client.GetLimitsAsync("AutoPilot", CancellationToken.None));
        Assert.Equal("session_taken", taken.Code);
        Assert.True(taken.IsSessionYield);
        Assert.Equal(0, handler.Count("auth/login")); // không giành lại phiên → không đẩy Minsu ra
        Assert.Equal((_time.Now, _time.Now.AddHours(3)), (_store.TakenAt, _store.Session.YieldUntil));
        Assert.Null(_store.Session.AccessToken);

        // Trong 3 giờ nhường: từ chối ngay, không gửi gì tới ZIK — kể cả client mới (job khác) đọc phiên từ store.
        var sent = handler.Requests.Count;
        _time.Now = _time.Now.AddHours(2);
        var yielded = await Assert.ThrowsAsync<ZikException>(() => ZikTestKit.Client(handler, _store, _time).GetLimitsAsync("AutoPilot", CancellationToken.None));
        Assert.Equal("session_yielded", yielded.Code);
        Assert.Equal(sent, handler.Requests.Count);

        // Hết hạn nhường: đăng nhập lại bình thường, xóa mốc nhường.
        _time.Now = _time.Now.AddMinutes(61);
        var limits = await ZikTestKit.Client(handler, _store, _time).GetLimitsAsync("AutoPilot", CancellationToken.None);
        Assert.Equal(9, limits.ScansLeft);
        Assert.Equal(1, handler.Count("auth/login"));
        Assert.Null(_store.Session.YieldUntil);
    }

    [Fact]
    public async Task Unauthorized_because_another_server_job_relogged_in_adopts_its_token_without_yielding()
    {
        var mine = ZikTestKit.Jwt(_time.Now.AddHours(3), "mine");
        var theirs = ZikTestKit.Jwt(_time.Now.AddHours(5), "theirs");
        _store.Session = new ZikSession(mine, _time.Now.AddHours(3), new Dictionary<string, string> { ["refresh_token"] = "r1" }, _time.Now.AddHours(-2), false);
        var handler = new FakeZikHandler(r => r.Path switch
        {
            "user/limits?tool=AutoPilot" when r.Authorization == $"Bearer {theirs}" => ZikTestKit.Json(ZikTestKit.Fixture("limits.json")),
            "user/limits?tool=AutoPilot" when r.Authorization == $"Bearer {mine}" && _store.Session.AccessToken == mine => ZikTestKit.Json(ZikTestKit.Fixture("limits.json")),
            "user/limits?tool=AutoPilot" => new HttpResponseMessage(HttpStatusCode.Unauthorized),
            _ => NotFound()
        });
        var client = ZikTestKit.Client(handler, _store, _time);
        await client.GetLimitsAsync("AutoPilot", CancellationToken.None);

        // Job khác của máy chủ vừa đăng nhập lại (ZIK chỉ giữ một phiên) → token của client này bị thay.
        _store.Session = _store.Session with { AccessToken = theirs, AccessTokenExpiresAt = _time.Now.AddHours(5) };
        var limits = await client.GetLimitsAsync("AutoPilot", CancellationToken.None);

        Assert.Equal(9, limits.ScansLeft);
        Assert.Null(_store.TakenAt);
        Assert.Null(_store.Session.YieldUntil);
        Assert.Equal(0, handler.Count("auth/login"));
    }

    [Fact]
    public async Task Second_unauthorized_after_relogin_is_an_http_error()
    {
        var handler = new FakeZikHandler(r => r.Path switch
        {
            "auth/login" => ZikTestKit.Json(ZikTestKit.LoginOk(ZikTestKit.Jwt(_time.Now.AddHours(5)))),
            _ => new HttpResponseMessage(HttpStatusCode.Unauthorized)
        });
        var client = ZikTestKit.Client(handler, _store, _time);

        var error = await Assert.ThrowsAsync<ZikException>(() => client.GetLimitsAsync("AutoPilot", CancellationToken.None));

        Assert.Equal("http_error", error.Code);
        Assert.Equal(1, handler.Count("auth/login")); // lần 401 thứ hai không đăng nhập thêm (giãn 1 giờ)
    }

    [Fact]
    public async Task Rejected_login_blocks_until_reconnect()
    {
        var handler = new FakeZikHandler(r => r.Path == "auth/login"
            ? ZikTestKit.Json("{\"message\":\"Invalid credentials\",\"success\":false}", HttpStatusCode.BadRequest)
            : NotFound());
        var client = ZikTestKit.Client(handler, _store, _time);

        var first = await Assert.ThrowsAsync<ZikException>(() => client.GetLimitsAsync("AutoPilot", CancellationToken.None));
        Assert.Equal("login_failed", first.Code);
        Assert.True(_store.Session.LoginBlocked);
        Assert.NotNull(_store.LastLoginError);

        _time.Now = _time.Now.AddHours(3);
        var second = await Assert.ThrowsAsync<ZikException>(() => ZikTestKit.Client(handler, _store, _time).GetLimitsAsync("AutoPilot", CancellationToken.None));
        Assert.Equal("login_blocked", second.Code);
        Assert.Equal(1, handler.Count("auth/login"));
    }

    [Fact]
    public async Task Success_false_payload_is_a_bad_response()
    {
        var handler = WithLogin(r => r.Path.StartsWith("user/limits") ? ZikTestKit.Json("{\"message\":\"Object reference not set\",\"success\":false}") : null);

        var error = await Assert.ThrowsAsync<ZikException>(() => ZikTestKit.Client(handler, _store, _time).GetLimitsAsync("AutoPilot", CancellationToken.None));

        Assert.Equal("bad_response", error.Code);
    }

    [Fact]
    public async Task Trending_rows_without_item_id_are_skipped_and_string_numbers_are_read()
    {
        var handler = WithLogin(r => r.Path.StartsWith("DashboardInsight/TrendingProducts") ? ZikTestKit.Json(ZikTestKit.Fixture("trending.json")) : null);

        var result = await ZikTestKit.Client(handler, _store, _time).GetTrendingProductsAsync("amazon.com", CancellationToken.None);

        Assert.Equal(1, result.SkippedRows);
        Assert.Equal(4, result.Items.Count);
        var first = result.Items[0];
        Assert.Equal(new ZikTrendingProduct("389644974879", "B07DGP6T45", "U-POL Raptor Adhesion Promoter 1K Aerosol Automotive, Clear, 12oz, 2 Pack",
            51.99m, 17.45m, 1, 3, "tcpglobal", "https://i.ebayimg.com/images/g/cLEAAeSwhLRqFWCl/s-l1600.webp", true), first);
        var strings = result.Items.Single(i => i.Asin == "B0STRING01");
        Assert.Equal(("111222333444", 12.50m, 3.10m, 7, 70), (strings.EbayItemId, strings.Price, strings.Profit, strings.Sales, strings.TotalSold));
        Assert.Contains(handler.Requests, r => r.Path == "DashboardInsight/TrendingProducts?selling=ebay.com&businessModel=dropshipping&sourceProduct=amazon.com&productSource=none");
    }

    [Fact]
    public async Task Autopilot_scans_and_result_page_are_parsed()
    {
        var handler = WithLogin(r => r.Path switch
        {
            "AutoPilot/LoadScans" => ZikTestKit.Json(ZikTestKit.Fixture("scans.json")),
            "AutoPilot/loadScan" => ZikTestKit.Json(ZikTestKit.Fixture("scan-page.json")),
            _ => null
        });
        var client = ZikTestKit.Client(handler, _store, _time);

        var scans = await client.GetAutopilotScansAsync(CancellationToken.None);
        var page = await client.GetAutopilotScanPageAsync(194845, 50, 50, CancellationToken.None);

        Assert.Equal(new ZikAutopilotScan(194845, "High revenue Amazon.com Products", "US", 2, 30, new DateTimeOffset(2026, 10, 10, 15, 22, 8, 210, TimeSpan.Zero), true), scans[0]);
        Assert.Equal("Ali", scans[1].Supplier);
        Assert.Equal(2, page.RecordsTotal);
        var row = page.Rows[0];
        Assert.Equal(("206296511063", "B0009RF9PA", 29.97m, 39.99m, 42, 10, 4.12m, 13.75m, 600m, 70m),
            (row.EbayItemId, row.Asin, row.SupplierPrice, row.EbayPrice, row.Sales, row.Competition, row.Profit, row.RoiPercent, row.SellThroughPercent, row.SuccessRatePercent));
        Assert.Equal("https://www.amazon.com/dp/B0009RF9PA", row.SupplierUrl);
        using var body = JsonDocument.Parse(handler.Requests.Last().Body!);
        Assert.Equal(194845, body.RootElement.GetProperty("autoScanId").GetInt64());
        Assert.Equal(50, body.RootElement.GetProperty("start").GetInt32());
        Assert.Equal("Sales", body.RootElement.GetProperty("sortColumn").GetString());
    }

    [Fact]
    public async Task Start_scan_sends_exactly_the_body_the_zik_page_sends()
    {
        var handler = WithLogin(r => r.Path == "AutoPilot/StartScan" ? ZikTestKit.Json("{\"message\":\"OK\",\"success\":true}") : null);
        var original = new ZikAutopilotFilters { Supplier = "US", SaleRange = 30, PriceFrom = 30, PriceTo = 500, SalesFrom = 30, CompetitionFrom = 5, NumberOfProducts = 100 };

        await ZikTestKit.Client(handler, _store, _time).StartAutopilotScanAsync(original, "High revenue Amazon.com Products", CancellationToken.None);

        var sent = JsonNode.Parse(handler.Requests.Single(r => r.Path == "AutoPilot/StartScan").Body!);
        var expected = JsonNode.Parse(ZikTestKit.Fixture("start-scan-body.json"));
        Assert.True(JsonNode.DeepEquals(expected, sent), sent!.ToJsonString());
    }

    [Fact]
    public async Task Secrets_never_reach_the_log()
    {
        var token = ZikTestKit.Jwt(_time.Now.AddHours(5), "secret");
        var logger = new ListLogger<ZikClient>();
        var handler = new FakeZikHandler(r => r.Path switch
        {
            "auth/login" => ZikTestKit.Json(ZikTestKit.LoginOk(token), HttpStatusCode.OK, "refresh_token=cookie-secret; Path=/"),
            _ => new HttpResponseMessage(HttpStatusCode.InternalServerError)
        });

        await Assert.ThrowsAsync<ZikException>(() => ZikTestKit.Client(handler, _store, _time, logger).GetLimitsAsync("AutoPilot", CancellationToken.None));

        Assert.NotEmpty(logger.Messages);
        Assert.DoesNotContain(logger.Messages, m => m.Contains(token) || m.Contains("cookie-secret") || m.Contains(ZikTestKit.Password));
    }

    private FakeZikHandler WithLogin(Func<RecordedRequest, HttpResponseMessage?> route)
    {
        var token = ZikTestKit.Jwt(_time.Now.AddHours(5));
        return new FakeZikHandler(r => r.Path == "auth/login" ? ZikTestKit.Json(ZikTestKit.LoginOk(token)) : route(r) ?? NotFound());
    }
}

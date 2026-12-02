using System.Net;
using EbayManager.Api.Integrations.Zik;

namespace EbayManager.Api.Tests;

/// <summary>TR.6: bộ điều tốc ZIK chung — tăng dần khi êm, ZIK báo 429 thì giảm một nửa và nghỉ 10 phút.</summary>
public class ZikPacerTests
{
    private readonly FakeTime _time = new();

    [Fact]
    public async Task Rate_climbs_two_calls_per_calm_hour_up_to_the_cap()
    {
        var pacer = new ZikPacer(_time);
        pacer.Configure(maxRate: 24, savedRate: null);
        Assert.Equal((20, TimeSpan.FromSeconds(3)), (pacer.Rate, pacer.Interval(TimeSpan.FromSeconds(1))));

        _time.Now = _time.Now.AddMinutes(59);
        await pacer.WaitTurnAsync(TimeSpan.Zero, CancellationToken.None);
        Assert.Equal(20, pacer.Rate);
        _time.Now = _time.Now.AddMinutes(2);
        await pacer.WaitTurnAsync(TimeSpan.Zero, CancellationToken.None);
        Assert.Equal(22, pacer.Rate);
        _time.Now = _time.Now.AddHours(1);
        await pacer.WaitTurnAsync(TimeSpan.Zero, CancellationToken.None);
        _time.Now = _time.Now.AddHours(1);
        await pacer.WaitTurnAsync(TimeSpan.Zero, CancellationToken.None);
        Assert.Equal(24, pacer.Rate); // trần
    }

    [Fact]
    public async Task Throttle_halves_the_rate_refuses_calls_for_ten_minutes_then_resumes()
    {
        var pacer = new ZikPacer(_time);
        pacer.Configure(maxRate: 40, savedRate: 30);
        Assert.Equal(30, pacer.Rate); // lấy tốc độ đã ghi DB sau khi khởi động lại

        pacer.OnThrottled();
        pacer.OnThrottled(); // lệnh song song cùng bị 429 → chỉ giảm một lần
        Assert.Equal(15, pacer.Rate);
        var refused = await Assert.ThrowsAsync<ZikException>(() => pacer.WaitTurnAsync(TimeSpan.Zero, CancellationToken.None));
        Assert.Equal("rate_limited", refused.Code);

        _time.Now = _time.Now + ZikPacer.Cooldown + TimeSpan.FromSeconds(1);
        await pacer.WaitTurnAsync(TimeSpan.Zero, CancellationToken.None);
        pacer.Configure(maxRate: 40, savedRate: 30);
        Assert.Equal(15, pacer.Rate); // chỉ lấy tốc độ DB lần đầu
        for (var i = 0; i < 5; i++) pacer.OnThrottled();
        Assert.True(pacer.Rate >= ZikPacer.MinRate);
    }

    [Fact]
    public async Task Zik_429_makes_the_client_throttle_the_whole_process()
    {
        var store = new InMemoryZikSessionStore
        {
            Session = new ZikSession(ZikTestKit.Jwt(_time.Now.AddHours(4)), _time.Now.AddHours(4), new Dictionary<string, string>(), _time.Now.AddHours(-1), false)
        };
        var pacer = new ZikPacer(_time);
        var handler = new FakeZikHandler(_ => new HttpResponseMessage(HttpStatusCode.TooManyRequests));
        var client = ZikTestKit.Client(handler, store, _time, pacer: pacer);

        var error = await Assert.ThrowsAsync<ZikException>(() => client.FindAmazonMatchAsync("386898381103", 13.99m, CancellationToken.None));

        Assert.Equal("rate_limited", error.Code);
        Assert.Equal(ZikPacer.StartRate / 2, pacer.Rate);
        Assert.Equal(_time.Now + ZikPacer.Cooldown, pacer.CooldownUntil);
        Assert.Null(store.Session.YieldUntil); // không phải bị chiếm phiên

        // Trong 10 phút nghỉ, client (có điều tốc) từ chối luôn — không gửi gì sang ZIK.
        var paced = ZikTestKit.Client(handler, store, _time, pacer: pacer, minRequestInterval: TimeSpan.FromMilliseconds(1));
        handler.Requests.Clear();
        var refused = await Assert.ThrowsAsync<ZikException>(() => paced.FindAmazonMatchAsync("386898381103", 13.99m, CancellationToken.None));
        Assert.Equal("rate_limited", refused.Code);
        Assert.Empty(handler.Requests);
    }
}

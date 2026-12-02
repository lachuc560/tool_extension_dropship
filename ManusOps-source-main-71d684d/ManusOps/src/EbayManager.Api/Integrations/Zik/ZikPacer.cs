namespace EbayManager.Api.Integrations.Zik;

/// <summary>
/// Bộ điều tốc chung cho MỌI lệnh gửi ZIK của tiến trình (đồng bộ, quét keyword, các luồng kéo kho chạy song song).
/// Giãn đều điểm bắt đầu các lệnh theo tốc độ hiện tại (lệnh/phút). Tăng dần: mỗi giờ êm (không bị ZIK báo 429) +2 lệnh/phút tới trần;
/// ZIK báo 429 → giảm một nửa và nghỉ 10 phút (mọi lệnh trong lúc nghỉ báo "rate_limited", không gửi đi).
/// Một tiến trình API duy nhất trên VPS → trạng thái trong bộ nhớ là đủ; tốc độ hiện tại được ghi DB mỗi phút để khởi động lại không về đầu.
/// </summary>
public class ZikPacer
{
    public const int StartRate = 20;
    public const int MinRate = 6;
    public const int DefaultMaxRate = Entities.ZikPacerDefaults.MaxRate;
    public const int StepUp = 2;
    public static readonly TimeSpan RaiseEvery = TimeSpan.FromHours(1);
    public static readonly TimeSpan Cooldown = TimeSpan.FromMinutes(10);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly object _lock = new();
    private readonly TimeProvider _time;
    private DateTimeOffset _lastStart = DateTimeOffset.MinValue;
    private DateTimeOffset _calmSince;
    private bool _seeded;

    public ZikPacer(TimeProvider time)
    {
        _time = time;
        _calmSince = time.GetUtcNow();
    }

    public int Rate { get; private set; } = StartRate;
    public int MaxRate { get; private set; } = DefaultMaxRate;
    public DateTimeOffset? CooldownUntil { get; private set; }
    public DateTimeOffset? LastThrottledAt { get; private set; }

    /// <summary>Lần đầu: lấy tốc độ đã ghi DB (khởi động lại không về 20); mỗi phút: nhận trần mới từ cài đặt.</summary>
    public void Configure(int maxRate, int? savedRate)
    {
        lock (_lock)
        {
            MaxRate = Math.Clamp(maxRate, MinRate, 120);
            if (!_seeded && savedRate is { } saved) Rate = saved;
            _seeded = true;
            Rate = Math.Clamp(Rate, MinRate, MaxRate);
        }
    }

    /// <summary>Khoảng giãn giữa hai lệnh: 60 giây / tốc độ, không dưới <paramref name="floor"/>.</summary>
    public TimeSpan Interval(TimeSpan floor)
    {
        var interval = TimeSpan.FromSeconds(60.0 / Rate);
        return interval > floor ? interval : floor;
    }

    /// <summary>Chờ tới lượt gửi một lệnh. Đang nghỉ vì 429 → ném "rate_limited" ngay (không gửi).</summary>
    public async Task WaitTurnAsync(TimeSpan floor, CancellationToken cancellationToken)
    {
        ThrowIfCooling();
        await _gate.WaitAsync(cancellationToken);
        try
        {
            ThrowIfCooling();
            var wait = _lastStart + Interval(floor) - _time.GetUtcNow();
            if (wait > TimeSpan.Zero)
            {
                await Task.Delay(wait, cancellationToken);
                ThrowIfCooling(); // trong lúc chờ có lệnh khác vừa bị 429
            }

            _lastStart = _time.GetUtcNow();
            MaybeRaise(_lastStart);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>ZIK trả 429: giảm một nửa, nghỉ 10 phút, đếm lại giờ êm từ lúc hết nghỉ.</summary>
    public void OnThrottled()
    {
        lock (_lock)
        {
            var now = _time.GetUtcNow();
            if (CooldownUntil > now) return; // nhiều lệnh song song cùng bị 429 → chỉ tính một lần
            Rate = Math.Max(MinRate, Rate / 2);
            CooldownUntil = now + Cooldown;
            LastThrottledAt = now;
            _calmSince = now + Cooldown;
        }
    }

    private void MaybeRaise(DateTimeOffset now)
    {
        lock (_lock)
        {
            if (Rate >= MaxRate || now - _calmSince < RaiseEvery) return;
            Rate = Math.Min(MaxRate, Rate + StepUp);
            _calmSince = now;
        }
    }

    private void ThrowIfCooling()
    {
        DateTimeOffset? cooldown;
        lock (_lock) cooldown = CooldownUntil;
        if (cooldown is { } until && until > _time.GetUtcNow())
        {
            throw new ZikException("rate_limited", $"ZIK báo gọi quá nhanh — máy chủ giảm tốc còn {Rate} lệnh/phút và nghỉ tới {until:HH:mm} UTC.");
        }
    }
}

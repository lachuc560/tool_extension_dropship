using Hangfire;

namespace EbayManager.Api.Features.Trending.Research;

/// <summary>Hangfire "trending-research-tick" (mỗi phút): quét keyword / seller đến hạn theo nhịp, tối đa ~50 giây mỗi lần.</summary>
public class ResearchTickJob
{
    private readonly ResearchRunner _runner;

    public ResearchTickJob(ResearchRunner runner) => _runner = runner;

    [AutomaticRetry(Attempts = 0)]
    [DisableConcurrentExecution(120)]
    public Task Execute() => Execute(CancellationToken.None); // job xếp hàng trước bản 2026-10-11 (không có token)

    /// <summary>Token tắt máy của Hangfire: deploy → dừng ngay, trả khóa (không treo ~10 phút như khi tiến trình bị giết giữa lượt).</summary>
    [AutomaticRetry(Attempts = 0)]
    [DisableConcurrentExecution(120)]
    public async Task Execute(CancellationToken cancellationToken)
    {
        // 45 giây: lệnh ZIK còn chờ lượt ở bộ điều tốc chung với các luồng kéo kho → lượt xong trong ~1 phút.
        await _runner.RunAsync(maxCalls: 60, window: TimeSpan.FromSeconds(45), (wait, ct) => Task.Delay(wait, ct), cancellationToken);
    }
}

/// <summary>Hangfire "trending-research-nightly" (02:00 giờ VN): nạp keyword từ kho sản phẩm, quét lại ngẫu nhiên keyword nguội.</summary>
public class ResearchNightlyJob
{
    private readonly ResearchSources _sources;

    public ResearchNightlyJob(ResearchSources sources) => _sources = sources;

    [AutomaticRetry(Attempts = 0)]
    [DisableConcurrentExecution(30 * 60)]
    public async Task Execute()
    {
        await _sources.NightlyAsync(CancellationToken.None);
    }
}

/// <summary>Chạy một lần mỗi khi API khởi động: tính lại điểm sản phẩm theo công thức mới nhất (deploy đổi công thức thì bảng xếp hạng đúng ngay).</summary>
public class ResearchRescoreJob
{
    private readonly ResearchSources _sources;

    public ResearchRescoreJob(ResearchSources sources) => _sources = sources;

    [AutomaticRetry(Attempts = 0)]
    [DisableConcurrentExecution(30 * 60)]
    public async Task Execute()
    {
        await _sources.RescoreOpenItemsAsync(CancellationToken.None);
    }
}

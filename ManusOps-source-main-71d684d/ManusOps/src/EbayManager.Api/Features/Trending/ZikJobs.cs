using Hangfire;

namespace EbayManager.Api.Features.Trending;

/// <summary>Hangfire "trending-zik-sync" (6 giờ/lần) + lượt xếp sau Quét mới / tự quét. Sau đồng bộ: nạp ngách / sự kiện / seller nóng vào kho nghiên cứu.</summary>
public class ZikSyncJob
{
    private readonly ZikService _zik;
    private readonly Research.ResearchSources _sources;

    public ZikSyncJob(ZikService zik, Research.ResearchSources sources)
    {
        _zik = zik;
        _sources = sources;
    }

    [AutomaticRetry(Attempts = 0)]
    [DisableConcurrentExecution(30 * 60)]
    public async Task Execute()
    {
        await _zik.SyncAsync(CancellationToken.None);
        await _sources.RefreshFromZikAsync(CancellationToken.None);
    }
}

/// <summary>Hangfire "trending-zik-autoscan" (mỗi ngày): tự quét Autopilot khi tới hạn và còn dư lượt.</summary>
public class ZikAutoScanJob
{
    private readonly ZikService _zik;

    public ZikAutoScanJob(ZikService zik) => _zik = zik;

    [AutomaticRetry(Attempts = 0)]
    [DisableConcurrentExecution(30 * 60)]
    public async Task Execute()
    {
        await _zik.RunAutoScanAsync(CancellationToken.None);
    }
}

using EbayManager.Api.BackgroundJobs;
using Hangfire;

namespace EbayManager.Api.Features.Inbox;

/// <summary>Xem ghi chú ở OrderSyncJob: mỗi store một scope, khoá chống chạy chồng.</summary>
public class InboxPollJob
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<InboxPollJob> _logger;

    public InboxPollJob(IServiceScopeFactory scopes, ILogger<InboxPollJob> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    [AutomaticRetry(Attempts = 0)]
    [DisableConcurrentExecution(60 * 10)]
    public async Task Execute()
    {
        await AccountSyncRunner.RunAsync<InboxService>(
            _scopes,
            _logger,
            InboxService.JobName,
            "Đồng bộ tin nhắn thất bại. Sẽ thử lại.",
            (service, account, ct) => service.SyncAccountAsync(account, ct));
    }
}

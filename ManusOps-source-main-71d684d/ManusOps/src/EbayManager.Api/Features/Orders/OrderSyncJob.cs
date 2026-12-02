using EbayManager.Api.BackgroundJobs;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Hangfire;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Orders;

/// <summary>
/// Mỗi store chạy trong một scope/DbContext riêng: lỗi của store này không làm hỏng change tracker của store khác,
/// và ghi nhận lỗi bằng context mới nên không ném lại trong khối catch. Khoá chống chạy chồng khi một lượt kéo dài hơn cron.
/// </summary>
public class OrderSyncJob
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<OrderSyncJob> _logger;

    public OrderSyncJob(IServiceScopeFactory scopes, ILogger<OrderSyncJob> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    [AutomaticRetry(Attempts = 0)]
    [DisableConcurrentExecution(60 * 10)]
    public async Task Execute()
    {
        await AccountSyncRunner.RunAsync<OrderService>(
            _scopes,
            _logger,
            OrderService.JobName,
            "Đồng bộ đơn hàng thất bại. Sẽ thử lại.",
            (service, account, ct) => service.SyncAccountAsync(account, ct));
    }
}

using EbayManager.Api.Features.Inbox;
using EbayManager.Api.Features.Listings;
using EbayManager.Api.Features.Orders;
using EbayManager.Api.Features.AlertRules;
using Hangfire;
using Hangfire.Dashboard;

namespace EbayManager.Api.BackgroundJobs;

public class HangfireRecurringJobs : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        RecurringJob.AddOrUpdate<ListingSyncJob>("listings-sync", job => job.Execute(), "*/15 * * * *");
        RecurringJob.AddOrUpdate<OrderSyncJob>("orders-sync", job => job.Execute(), "*/5 * * * *");
        RecurringJob.AddOrUpdate<InboxPollJob>("inbox-poll", job => job.Execute(), "*/5 * * * *");
        RecurringJob.AddOrUpdate<EbayManager.Api.Features.Finance.FinanceSyncJob>("finance-sync", job => job.Execute(), "0 * * * *");
        RecurringJob.AddOrUpdate<AlertEvaluationJob>("alert-evaluation", job => job.Execute(), "*/5 * * * *");
        // ZIK (UTC): đồng bộ 6 giờ/lần lệch phút 15; tự quét kiểm mỗi ngày 02:30 (09:30 giờ VN).
        RecurringJob.AddOrUpdate<EbayManager.Api.Features.Trending.ZikSyncJob>("trending-zik-sync", job => job.Execute(), "15 */6 * * *");
        RecurringJob.AddOrUpdate<EbayManager.Api.Features.Trending.ZikAutoScanJob>("trending-zik-autoscan", job => job.Execute(), "30 2 * * *");
        // Nghiên cứu keyword / seller liên tục (mỗi phút, tự giữ nhịp + trần ngày); nạp kho từ sản phẩm mỗi đêm 19:00 UTC (02:00 VN).
        RecurringJob.AddOrUpdate<EbayManager.Api.Features.Trending.Research.ResearchTickJob>("trending-research-tick", job => job.Execute(CancellationToken.None), "* * * * *");
        RecurringJob.AddOrUpdate<EbayManager.Api.Features.Trending.Research.ResearchNightlyJob>("trending-research-nightly", job => job.Execute(), "0 19 * * *");
        // Kéo kho từ Product Explorer + tìm hàng Amazon cho sản phẩm chưa có nguồn (mỗi phút, nhịp ~12 giây, không tốn lượt ZIK).
        RecurringJob.AddOrUpdate<EbayManager.Api.Features.Trending.Research.CatalogTickJob>("trending-catalog-tick", job => job.Execute(CancellationToken.None), "* * * * *");
        // Mỗi lần khởi động (deploy): tính lại điểm sản phẩm theo công thức hiện tại.
        BackgroundJob.Enqueue<EbayManager.Api.Features.Trending.Research.ResearchRescoreJob>(job => job.Execute());
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

public class HangfireDevOnlyFilter : Hangfire.Dashboard.IDashboardAuthorizationFilter
{
    public bool Authorize(DashboardContext context) =>
        context.GetHttpContext().User.IsInRole(nameof(Entities.UserRole.SystemAdmin));
}

using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.BackgroundJobs;

/// <summary>
/// Chạy một thao tác đồng bộ cho từng store Active, mỗi store trong một DI scope (DbContext) riêng.
/// Lỗi của một store được ghi bằng scope mới để không dùng lại change tracker đã hỏng.
/// </summary>
public static class AccountSyncRunner
{
    public static async Task RunAsync<TService>(
        IServiceScopeFactory scopes,
        ILogger logger,
        string jobName,
        string safeFailureMessage,
        Func<TService, EbayAccount, CancellationToken, Task> sync,
        CancellationToken cancellationToken = default)
        where TService : notnull
    {
        List<Guid> accountIds;
        using (var listScope = scopes.CreateScope())
        {
            var db = listScope.ServiceProvider.GetRequiredService<AppDbContext>();
            accountIds = await db.EbayAccounts
                .Where(a => a.Status == EbayAccountStatus.Active)
                .Select(a => a.Id)
                .ToListAsync(cancellationToken);
        }

        foreach (var accountId in accountIds)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var account = await db.EbayAccounts.FirstOrDefaultAsync(a => a.Id == accountId, cancellationToken);
                if (account is null || account.Status != EbayAccountStatus.Active)
                {
                    continue;
                }

                var service = scope.ServiceProvider.GetRequiredService<TService>();
                await sync(service, account, cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "{Job} sync failed for account {Id}", jobName, accountId);
                await RecordFailureAsync(scopes, logger, accountId, jobName, safeFailureMessage, cancellationToken);
            }
        }
    }

    private static async Task RecordFailureAsync(
        IServiceScopeFactory scopes,
        ILogger logger,
        Guid accountId,
        string jobName,
        string safeFailureMessage,
        CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var account = await db.EbayAccounts.FirstOrDefaultAsync(a => a.Id == accountId, cancellationToken);
            if (account is not null)
            {
                account.LastError = safeFailureMessage;
            }

            await SyncHealthTracker.MarkFailureAsync(db, accountId, jobName, safeFailureMessage, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not record {Job} failure for account {Id}", jobName, accountId);
        }
    }
}

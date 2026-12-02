using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.BackgroundJobs;

/// <summary>
/// Ghi nhận chuỗi lỗi liên tiếp theo cửa hàng + loại đồng bộ. Chỉ lưu thông báo an toàn,
/// không ghi exception hoặc request URI có thể chứa dữ liệu nhạy cảm.
/// </summary>
public static class SyncHealthTracker
{
    public static void MarkSuccess(SyncCheckpoint checkpoint, DateTimeOffset now)
    {
        checkpoint.ConsecutiveFailures = 0;
        checkpoint.FailureSequenceStartedAt = null;
        checkpoint.LastError = null;
        checkpoint.LastSucceededAt = now;
        checkpoint.UpdatedAt = now;
    }

    public static async Task MarkFailureAsync(
        AppDbContext db,
        Guid ebayAccountId,
        string jobName,
        string safeMessage,
        CancellationToken cancellationToken = default)
    {
        var checkpoint = db.SyncCheckpoints.Local.FirstOrDefault(item =>
                item.EbayAccountId == ebayAccountId && item.JobName == jobName)
            ?? await db.SyncCheckpoints.FirstOrDefaultAsync(item =>
                item.EbayAccountId == ebayAccountId && item.JobName == jobName,
                cancellationToken);
        var now = DateTimeOffset.UtcNow;
        if (checkpoint is null)
        {
            checkpoint = new SyncCheckpoint
            {
                Id = Guid.NewGuid(),
                EbayAccountId = ebayAccountId,
                JobName = jobName
            };
            db.SyncCheckpoints.Add(checkpoint);
        }

        if (checkpoint.ConsecutiveFailures == 0)
        {
            checkpoint.FailureSequenceStartedAt = now;
        }

        checkpoint.ConsecutiveFailures++;
        checkpoint.LastFailedAt = now;
        checkpoint.LastError = safeMessage;
        checkpoint.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);
    }
}

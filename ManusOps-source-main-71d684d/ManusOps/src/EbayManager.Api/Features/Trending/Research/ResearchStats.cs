using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Trending.Research;

/// <summary>Chụp số keyword Hot / Active của ngày hiện tại vào ResearchDailyStats (chỉ job quét gọi — một luồng).</summary>
public static class ResearchStats
{
    public static async Task SnapshotAsync(AppDbContext db, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var day = DateOnly.FromDateTime(now.UtcDateTime);
        var hot = await db.ResearchKeywords.CountAsync(k => k.Status == ResearchStatus.Active && k.Heat == ResearchHeat.Hot, cancellationToken);
        var active = await db.ResearchKeywords.CountAsync(k => k.Status == ResearchStatus.Active, cancellationToken);
        var row = await db.ResearchDailyStats.FirstOrDefaultAsync(x => x.Day == day, cancellationToken);
        if (row is null)
        {
            row = new ResearchDailyStat { Day = day };
            db.ResearchDailyStats.Add(row);
        }

        row.HotKeywords = hot;
        row.ActiveKeywords = active;
        row.UpdatedAt = now;
    }
}

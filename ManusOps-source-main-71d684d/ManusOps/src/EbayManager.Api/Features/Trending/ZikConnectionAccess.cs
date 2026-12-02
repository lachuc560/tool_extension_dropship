using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Integrations.Zik;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Trending;

internal static class ZikConnectionAccess
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>Dòng ZikConnections duy nhất; tạo với cài đặt tự quét mặc định nếu chưa có.</summary>
    public static async Task<ZikConnection> GetZikConnectionAsync(this AppDbContext db, CancellationToken cancellationToken)
    {
        var row = await db.ZikConnections.FirstOrDefaultAsync(x => x.Id == ZikConnection.SingletonId, cancellationToken);
        if (row is not null) return row;
        row = new ZikConnection { Id = ZikConnection.SingletonId, AutoScanFiltersJson = SerializeFilters(new ZikAutopilotFilters()) };
        db.ZikConnections.Add(row);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return row;
        }
        catch (DbUpdateException)
        {
            // Lệnh khác vừa tạo cùng lúc (va khóa chính Id cố định) → bỏ bản của mình, đọc bản đã có.
            db.Entry(row).State = EntityState.Detached;
            return await db.ZikConnections.FirstAsync(x => x.Id == ZikConnection.SingletonId, cancellationToken);
        }
    }

    public static ZikAutopilotFilters ReadFilters(ZikConnection row)
    {
        if (string.IsNullOrWhiteSpace(row.AutoScanFiltersJson)) return new ZikAutopilotFilters();
        try
        {
            return JsonSerializer.Deserialize<ZikAutopilotFilters>(row.AutoScanFiltersJson, Json) ?? new ZikAutopilotFilters();
        }
        catch (JsonException)
        {
            return new ZikAutopilotFilters();
        }
    }

    public static string SerializeFilters(ZikAutopilotFilters filters) => JsonSerializer.Serialize(filters, Json);
}

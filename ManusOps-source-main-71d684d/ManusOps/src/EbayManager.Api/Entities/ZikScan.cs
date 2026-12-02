namespace EbayManager.Api.Entities;

/// <summary>Một lượt quét Autopilot bên ZIK (do người hoặc app bắt đầu) và mức đã kéo kết quả về.</summary>
public class ZikScan
{
    public Guid Id { get; set; }
    public long ZikScanId { get; set; }
    public string Tool { get; set; } = "Autopilot";
    public string Name { get; set; } = string.Empty;
    public string Supplier { get; set; } = string.Empty; // mã ZIK: US / UK / WAL / Ali
    public int ItemFound { get; set; }
    public int ItemsPulled { get; set; }
    public DateTimeOffset ZikCreatedAt { get; set; }
    public DateTimeOffset? PulledAt { get; set; }
    public bool StartedByApp { get; set; }
    public string? FiltersJson { get; set; }
}

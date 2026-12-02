namespace EbayManager.Api.Entities;

/// <summary>
/// Không gian xuất CSV eBay của một team: cấu hình và danh mục đọc từ template .xlsx.
/// Tách khỏi Product vì lô crawl (có thể thiếu ảnh, hàng trăm biến thể) không đi qua xử lý ảnh/AI tự động.
/// </summary>
public class EbayCsvWorkspace
{
    public Guid TeamId { get; set; }
    public Guid OwnerUserId { get; set; }
    public Team Team { get; set; } = null!;
    public string ConfigJson { get; set; } = "{}";
    public int ConfigVersion { get; set; }
    public string? CatalogJson { get; set; }
    public int CatalogVersion { get; set; }
    public string SiteErrorsJson { get; set; } = "[]";
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>Một sản phẩm crawl về: DataJson là bản đã chuẩn hóa, gồm cả phần seller sửa (edits).</summary>
public class EbayCsvProduct
{
    public Guid Id { get; set; }
    public Guid TeamId { get; set; }
    public Guid OwnerUserId { get; set; }
    public Team Team { get; set; } = null!;
    /// <summary>Mã ổn định theo site + mã sản phẩm nguồn, để nhập lại chỉ cập nhật chứ không nhân đôi.</summary>
    public string ExternalId { get; set; } = string.Empty;
    public string DataJson { get; set; } = "{}";
    public int Version { get; set; } = 1;
    public string? UpdatedByName { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

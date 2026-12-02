namespace EbayManager.Api.Entities;

/// <summary>
/// Template mockup ảnh main (AI Studio) — thư viện DÙNG CHUNG toàn hệ thống (Minsu chốt 2026-10-11). DesignJson: khung 1600×1600, nền, các lớp
/// (ô ảnh sản phẩm, chữ / badge, hình, ảnh từ thư viện). Template có sẵn (IsBuiltIn) chỉ nhân bản, không sửa / xóa.
/// </summary>
public class MockupTemplate
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Tags { get; set; }
    public string DesignJson { get; set; } = "{}";
    public string? ThumbnailUrl { get; set; }
    public bool IsBuiltIn { get; set; }
    public bool IsDefault { get; set; }
    /// <summary>Có chữ / badge / hình / ảnh phủ lên ảnh sản phẩm (eBay không khuyến khích trên ảnh chính) — hiện nhãn nhắc.</summary>
    public bool HasOverlay { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public int UsageCount { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? DeletedAt { get; set; }
}

/// <summary>Ảnh trong thư viện tài sản (logo, badge, khung PNG từ Canva) — dùng chung; tệp nằm trong media/assets trên VPS.</summary>
public class MockupAsset
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public int Width { get; set; }
    public int Height { get; set; }
    public long Bytes { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? DeletedAt { get; set; }
}

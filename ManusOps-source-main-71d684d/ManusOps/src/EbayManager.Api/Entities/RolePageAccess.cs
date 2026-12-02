namespace EbayManager.Api.Entities;

/// <summary>Override quy?n m? trang theo vai tr?. Ch? luu kh?c bi?t so v?i m?c d?nh c?a PageAccessCatalog;
/// v?ng m?t nghia l? d?ng m?c d?nh. SystemAdmin lu?n du?c m? m?i trang, kh?ng luu override.</summary>
public class RolePageAccess
{
    public UserRole Role { get; set; }
    public string Path { get; set; } = string.Empty;
    public bool Allowed { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Guid? UpdatedByUserId { get; set; }
}

namespace EbayManager.Api.Entities;

public class User
{
    public Guid Id { get; set; }
    public Guid? TeamId { get; set; }
    public Team? Team { get; set; }
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public UserRole Role { get; set; }
    public bool IsActive { get; set; } = true;
    /// <summary>Nhân viên được Admin chỉ định duyệt đề xuất của AI agent (Admin luôn duyệt được).</summary>
    public bool CanReviewAgentProposals { get; set; }
    /// <summary>Đổi giá trị này để vô hiệu hoá mọi JWT đã cấp (đổi mật khẩu, đổi role/team, vô hiệu hoá).</summary>
    public string SecurityStamp { get; set; } = NewSecurityStamp();

    public static string NewSecurityStamp() => Guid.NewGuid().ToString("N");
    public void RotateSecurityStamp() => SecurityStamp = NewSecurityStamp();
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastLoginAt { get; set; }
}

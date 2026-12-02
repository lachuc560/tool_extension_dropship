using EbayManager.Api.Entities;

namespace EbayManager.Api.Common.Authorization;

public record PageAccessPage(string Path, string Label, string Group, IReadOnlyList<UserRole> Roles);

public static class PageAccessCatalog
{
    private static readonly UserRole[] Everyone = [UserRole.SystemAdmin, UserRole.TeamAdmin, UserRole.Employee, UserRole.Accountant];
    private static readonly UserRole[] Operations = [UserRole.SystemAdmin, UserRole.TeamAdmin, UserRole.Employee];
    private static readonly UserRole[] Reports = [UserRole.SystemAdmin, UserRole.TeamAdmin, UserRole.Accountant];
    private static readonly UserRole[] Managers = [UserRole.SystemAdmin, UserRole.TeamAdmin];
    private static readonly UserRole[] SystemOnly = [UserRole.SystemAdmin];

    public static readonly IReadOnlyList<PageAccessPage> Pages =
    [
        new("/dropship", "Tổng quan Dropship", "Tổng quan", Everyone),
        new("/pod", "Tổng quan POD", "Tổng quan", Everyone),
        new("/my-work", "Công việc", "Tổng quan", Everyone),
        new("/dropship/source-products", "Nguồn sản phẩm", "Kinh doanh", Everyone),
        new("/dropship/trending", "Sản phẩm trending", "Kinh doanh", SystemOnly),
        new("/dropship/products", "Sản phẩm", "Kinh doanh", Everyone),
        new("/dropship/listings", "Listing", "Kinh doanh", Everyone),
        new("/dropship/templates", "Mẫu listing", "Kinh doanh", Everyone),
        new("/dropship/crawler", "Thu thập sản phẩm", "Kinh doanh", Operations),
        new("/dropship/csv", "Xuất CSV eBay", "Kinh doanh", Operations),
        new("/dropship/csv-studio", "CSV Studio", "Kinh doanh", Operations),
        new("/dropship/ai", "AI Studio", "Kinh doanh", Operations),
        new("/orders", "Đơn hàng", "Vận hành", Everyone),
        new("/inbox", "Tin nhắn", "Vận hành", Everyone),
        new("/finance", "Tài chính", "Tài chính và phân tích", Reports),
        new("/analytics", "Phân tích", "Tài chính và phân tích", Reports),
        new("/account-health", "Sức khỏe tài khoản", "Vận hành", Everyone),
        new("/ebay-accounts", "Cửa hàng", "Cài đặt", Everyone),
        new("/users", "Thành viên và hiệu suất", "Cài đặt", Reports),
        new("/teams", "Danh sách team", "Cài đặt", SystemOnly),
        new("/staff-access", "Nhân sự và phân quyền", "Cài đặt", Managers),
        new("/settings/notifications", "Cảnh báo", "Cài đặt", Managers),
        new("/audit-logs", "Nhật ký hệ thống", "Cài đặt", Managers),
        new("/settings", "Cài đặt chung", "Cài đặt", Everyone),
    ];

    public static string HomePath(UserRole role) => role switch
    {
        UserRole.SystemAdmin => "/dropship",
        UserRole.TeamAdmin => "/ebay-accounts",
        UserRole.Employee => "/my-work",
        UserRole.Accountant => "/finance",
        _ => throw new ArgumentOutOfRangeException(nameof(role))
    };
}

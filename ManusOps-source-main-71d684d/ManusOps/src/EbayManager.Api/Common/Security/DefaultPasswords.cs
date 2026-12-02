namespace EbayManager.Api.Common.Security;

public static class DefaultPasswords
{
    private static readonly HashSet<string> Forbidden = new(StringComparer.OrdinalIgnoreCase)
    {
        "EbayAdmin12345",
        "password",
        "Password1",
        "admin",
        "admin123",
        "changeme",
        "change-me",
        "12345678",
        "letmein"
    };

    public static bool IsForbidden(string? password) =>
        !string.IsNullOrWhiteSpace(password) && Forbidden.Contains(password.Trim());

    /// <summary>Trả về thông báo lỗi tiếng Việt nếu mật khẩu không đạt chính sách, null nếu hợp lệ.</summary>
    public static string? Validate(string? password)
    {
        if (string.IsNullOrWhiteSpace(password) || password.Length < 10)
        {
            return "Mật khẩu phải từ 10 ký tự trở lên.";
        }

        if (IsForbidden(password))
        {
            return "Mật khẩu này nằm trong danh sách mặc định/dễ đoán, không được dùng.";
        }

        return null;
    }
}

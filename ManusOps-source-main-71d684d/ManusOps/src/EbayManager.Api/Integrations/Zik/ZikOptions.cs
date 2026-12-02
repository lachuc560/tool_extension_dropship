namespace EbayManager.Api.Integrations.Zik;

/// <summary>Cấu hình ZIK Analytics. Email/mật khẩu chỉ đọc từ .env (ZIK_EMAIL / ZIK_PASSWORD), không lưu DB, không log.</summary>
public class ZikOptions
{
    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string BaseUrl { get; set; } = "https://api.zikanalytics.com/";

    /// <summary>Sàn giãn giữa hai lệnh gửi ZIK; nhịp thật do <see cref="ZikPacer"/> (tốc độ tự điều chỉnh). 0 = không giãn (test).</summary>
    public TimeSpan MinRequestInterval { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Giãn tối thiểu giữa hai lần đăng nhập. Token ZIK chỉ sống 5 giờ và auth/refresh không gia hạn (thử 2026-10-10),
    /// nên mỗi lượt đồng bộ 6 giờ thường phải đăng nhập lại — 1 giờ đủ để không dồn đăng nhập khi lỗi liên tiếp.
    /// </summary>
    public TimeSpan ReloginCooldown { get; set; } = TimeSpan.FromHours(1);

    /// <summary>
    /// ZIK chỉ giữ MỘT phiên mỗi tài khoản (thử 2026-10-11: máy chủ đăng nhập thì trình duyệt của Minsu bị đẩy ra, và ngược lại).
    /// Khi token còn hạn bị từ chối — tức Minsu vừa đăng nhập ZIK trên trình duyệt — máy chủ nhường phiên chừng này rồi mới đăng nhập lại.
    /// </summary>
    public TimeSpan SessionYield { get; set; } = TimeSpan.FromHours(3);

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Email) && !string.IsNullOrWhiteSpace(Password);
}

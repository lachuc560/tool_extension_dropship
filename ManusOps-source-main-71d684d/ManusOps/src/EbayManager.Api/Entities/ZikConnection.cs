namespace EbayManager.Api.Entities;

/// <summary>
/// Một dòng duy nhất: phiên ZIK của máy chủ (token + cookie mã hóa bằng ITokenProtector), trạng thái đồng bộ,
/// hạn mức Autopilot và cài đặt tự quét. Mật khẩu ZIK không lưu ở đây — chỉ ở .env (ZIK_EMAIL / ZIK_PASSWORD).
/// </summary>
public class ZikConnection
{
    /// <summary>Id cố định của dòng duy nhất — hai lệnh cùng tạo lần đầu sẽ va khóa chính thay vì sinh hai dòng.</summary>
    public static readonly Guid SingletonId = new("7a1c0de0-2a4b-4c11-9f00-000000000001");

    public Guid Id { get; set; }

    public string? EncryptedAccessToken { get; set; }
    public DateTimeOffset? AccessTokenExpiresAt { get; set; }
    public string? EncryptedCookies { get; set; }
    public DateTimeOffset? LastLoginAt { get; set; }
    public string? LastLoginError { get; set; }
    public bool LoginBlocked { get; set; } // sai mật khẩu → ngừng thử tới khi SystemAdmin bấm "Thử kết nối lại"
    public DateTimeOffset? SessionTakenAt { get; set; } // ZIK từ chối token còn hạn → có người đăng nhập tài khoản ở nơi khác (ZIK chỉ giữ 1 phiên)
    public DateTimeOffset? SessionYieldUntil { get; set; } // máy chủ nhường phiên cho trình duyệt tới mốc này: không gọi ZIK
    /// <summary>Lần đầu đăng nhập ZIK thành công. Tự quét chờ 24 giờ sau mốc này để Minsu kịp kiểm phiên ZIK trên trình duyệt còn sống.</summary>
    public DateTimeOffset? ConnectedSince { get; set; }

    public DateTimeOffset? LastSyncAt { get; set; }
    public DateTimeOffset? LastSyncRequestedAt { get; set; }
    public string? LastSyncError { get; set; }
    public string? LastSyncErrorCode { get; set; } // mã ZikException (login_cooldown, http_error…) hoặc "db_error"
    public string? LastSyncStatsJson { get; set; }

    public int? AutopilotScansLeft { get; set; }
    public int? AutopilotScanLimit { get; set; }
    public DateTimeOffset? LimitsCheckedAt { get; set; }

    public bool AutoScanEnabled { get; set; } = true;
    public int AutoScanEveryDays { get; set; } = 3;
    public int AutoScanReserve { get; set; } = 3;
    public string? AutoScanFiltersJson { get; set; }
    public DateTimeOffset? LastAutoScanAt { get; set; }

    // Nghiên cứu liên tục theo keyword / seller (phần 2) — Category/Competitor Research không tính lượt, chỉ giữ nhịp.
    public bool ResearchEnabled { get; set; } = true;
    public int ResearchIntervalSeconds { get; set; } = 20;
    public int ResearchDailyCap { get; set; } = 3000;
    /// <summary>Ngày (UTC) của bộ đếm ResearchCallsToday.</summary>
    public DateOnly? ResearchCallsDate { get; set; }
    public int ResearchCallsToday { get; set; }
    public DateTimeOffset? ResearchLastCallAt { get; set; }
    public DateTimeOffset? ResearchPausedUntil { get; set; }
    public string? ResearchLastError { get; set; }
    public int ResearchMinItemSales { get; set; } = 10;
    public decimal ResearchMinPrice { get; set; } = 10;
    public decimal ResearchMaxPrice { get; set; } = 150;
    /// <summary>Bật thì keyword agent đề xuất phải chờ người duyệt mới được quét. Mặc định tắt: quét chỉ là đọc dữ liệu.</summary>
    public bool AgentKeywordsNeedReview { get; set; }
    public DateTimeOffset? ResearchSourcesRefreshedAt { get; set; }
    // Product Explorer + tìm hàng Amazon (CatalogRunner): vòng quét danh mục mỗi ngày, nhịp riêng, trần riêng.
    public bool ExplorerEnabled { get; set; } = true;
    public DateTimeOffset? ExplorerSweepStartedAt { get; set; }
    public DateTimeOffset? ExplorerSweepFinishedAt { get; set; }
    public int ExplorerCategoryIndex { get; set; }
    public int ExplorerPage { get; set; } = 1;
    public int? ExplorerSearchesLeftAtStart { get; set; } // mốc lượt "EbayPe": sau trang đầu và mỗi danh mục mà bị trừ thì tự tắt (bảo vệ 100 lượt/kỳ)
    public DateTimeOffset? ExplorerBaselineAt { get; set; } // lúc lấy mốc trên; sau lần nhường phiên thì lấy lại (Minsu có thể tự bấm Search)
    public int ExplorerPageFailures { get; set; } // lỗi liên tiếp ở trang hiện tại — 2 lần thì bỏ qua danh mục
    public string? ExplorerLastError { get; set; }
    public DateTimeOffset? CatalogPausedUntil { get; set; } // ZIK lỗi liên tiếp → kho nghỉ 30 phút (không chặn quét keyword)
    public DateOnly? CatalogCallsDate { get; set; }
    public int CatalogCallsToday { get; set; }
    public DateTimeOffset? CatalogLastCallAt { get; set; }
    /// <summary>Trần lệnh kéo kho mỗi ngày (các luồng Explorer / Amazon / Walmart / giá cộng chung).</summary>
    public int CatalogDailyCap { get; set; } = 30_000;
    /// <summary>Tốc độ ZIK tối đa (lệnh/phút, mọi lệnh của máy chủ) — bộ điều tốc tăng dần tới đây khi ZIK không báo 429.</summary>
    public int ZikRateMax { get; set; } = ZikPacerDefaults.MaxRate;
    /// <summary>Tốc độ hiện tại của bộ điều tốc, ghi mỗi phút (khởi động lại không về mức đầu).</summary>
    public int? ZikRatePerMinute { get; set; }
    public DateTimeOffset? CatalogHarvestedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>Mặc định của bộ điều tốc ZIK dùng ở entity (tránh entity phụ thuộc tầng tích hợp).</summary>
public static class ZikPacerDefaults
{
    public const int MaxRate = 40;
}

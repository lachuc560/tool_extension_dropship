using EbayManager.Api.Entities;
using EbayManager.Api.Features.Auth;
using EbayManager.Api.Integrations.Ebay;

namespace EbayManager.Api.Features.EbayAccounts;

public class ConnectEbayAccountRequest
{
    public Guid TeamId { get; set; }

    /// <summary>
    /// Cho phép mở liên kết xác thực ở trình duyệt hoặc hồ sơ Chrome khác (nhiều tài khoản eBay ở nhiều hồ sơ).
    /// Mặc định false: liên kết chỉ hoàn tất được trong đúng cửa sổ đã bấm nút, nhờ cookie nonce.
    /// Bật true sẽ bỏ ràng buộc đó, nên liên kết trở thành bí mật mang quyền: ai cầm được nó trong hạn
    /// đều gắn được cửa hàng eBay của họ vào team này. Lựa chọn được ghi vào nhật ký hệ thống.
    /// </summary>
    public bool AllowOtherBrowser { get; set; }
}

public class ConnectEbayAccountResponse
{
    public string AuthorizationUrl { get; set; } = string.Empty;
    public string Environment { get; set; } = "Sandbox";

    /// <summary>Liên kết này có mở được ở hồ sơ/trình duyệt khác không (theo lựa chọn lúc tạo).</summary>
    public bool AllowOtherBrowser { get; set; }

    /// <summary>Số phút liên kết còn hiệu lực, để giao diện hiển thị đúng thay vì ghi cứng.</summary>
    public int ExpiresInMinutes { get; set; }
}

public class EbayAccountDto
{
    public string? ListingStyleHint { get; set; }
    public Guid Id { get; set; }
    public Guid TeamId { get; set; }
    public string? TeamName { get; set; }
    public string Environment { get; set; } = "Sandbox";
    public string EbayUserId { get; set; } = string.Empty;
    public string? Username { get; set; }
    public string? StoreName { get; set; }
    public string? DisplayName { get; set; }
    public string Status { get; set; } = string.Empty;
    public DateTimeOffset AccessTokenExpiresAt { get; set; }
    public DateTimeOffset? LastSyncedAt { get; set; }
    public string? LastError { get; set; }
    public DateTimeOffset ConnectedAt { get; set; }
    public IReadOnlyList<UserDto> AssignedUsers { get; set; } = [];
    /// Chỉ trả ở GET list (UI-10) — null nghĩa là "không tải", không phải 0
    public int? ListingCount { get; set; }
    public int? OrderCount30d { get; set; }
    /// Sức khỏe từng job đồng bộ (orders/inbox/finance) từ SyncCheckpoints — chỉ trả ở GET list; null = không tải.
    public IReadOnlyList<SyncHealthDto>? SyncHealth { get; set; }

    public static EbayAccountDto From(EbayAccount account, string? teamName = null, int? listingCount = null, int? orderCount30d = null, IReadOnlyList<SyncHealthDto>? syncHealth = null) => new()
    {
        SyncHealth = syncHealth,
        Id = account.Id,
        TeamId = account.TeamId,
        TeamName = teamName ?? account.Team?.Name,
        Environment = account.Environment,
        EbayUserId = account.EbayUserId,
        Username = account.Username,
        StoreName = account.StoreName,
        DisplayName = account.DisplayName,
        ListingStyleHint = account.ListingStyleHint,
        ListingCount = listingCount,
        OrderCount30d = orderCount30d,
        Status = account.Status.ToString(),
        AccessTokenExpiresAt = account.AccessTokenExpiresAt,
        LastSyncedAt = account.LastSyncedAt,
        LastError = account.LastError,
        ConnectedAt = account.ConnectedAt,
        AssignedUsers = account.Assignments
            .Where(a => a.User is not null)
            .Select(a => UserDto.From(a.User))
            .ToList()
    };
}

/// <summary>Trạng thái một job đồng bộ của cửa hàng. LastError là thông báo an toàn (không chứa token/URL).</summary>
public class SyncHealthDto
{
    public string Job { get; set; } = string.Empty;
    public DateTimeOffset? CursorTime { get; set; }
    public DateTimeOffset? LastSucceededAt { get; set; }
    public DateTimeOffset? LastFailedAt { get; set; }
    public int ConsecutiveFailures { get; set; }
    public string? LastError { get; set; }

    public static SyncHealthDto From(SyncCheckpoint checkpoint) => new()
    {
        Job = checkpoint.JobName,
        CursorTime = checkpoint.CursorTime,
        LastSucceededAt = checkpoint.LastSucceededAt,
        LastFailedAt = checkpoint.LastFailedAt,
        ConsecutiveFailures = checkpoint.ConsecutiveFailures,
        LastError = checkpoint.LastError
    };
}

public class AssignEbayAccountRequest
{
    public List<Guid> UserIds { get; set; } = [];
}

public class RenameEbayAccountRequest
{
    public string? DisplayName { get; set; }
}

public class EbayNamedOptionDto
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
    public string? Detail { get; set; }

    public static EbayNamedOptionDto From(EbayNamedOption option) => new()
    {
        Id = option.Id,
        Name = option.Name,
        Enabled = option.Enabled,
        Detail = option.Detail
    };
}

public class EbayCategorySuggestionDto
{
    public string CategoryId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public bool Leaf { get; set; }

    public static EbayCategorySuggestionDto From(EbayCategorySuggestion suggestion) => new()
    {
        CategoryId = suggestion.CategoryId,
        Name = suggestion.Name,
        Path = suggestion.Path,
        Leaf = suggestion.Leaf
    };
}

public class EbayListingSetupDto
{
    public string MarketplaceId { get; set; } = "EBAY_US";
    public IReadOnlyList<EbayNamedOptionDto> Locations { get; set; } = [];
    public IReadOnlyList<EbayNamedOptionDto> FulfillmentPolicies { get; set; } = [];
    public IReadOnlyList<EbayNamedOptionDto> PaymentPolicies { get; set; } = [];
    public IReadOnlyList<EbayNamedOptionDto> ReturnPolicies { get; set; } = [];

    public static EbayListingSetupDto From(EbayListingSetup setup) => new()
    {
        MarketplaceId = setup.MarketplaceId,
        Locations = setup.Locations.Select(EbayNamedOptionDto.From).ToList(),
        FulfillmentPolicies = setup.FulfillmentPolicies.Select(EbayNamedOptionDto.From).ToList(),
        PaymentPolicies = setup.PaymentPolicies.Select(EbayNamedOptionDto.From).ToList(),
        ReturnPolicies = setup.ReturnPolicies.Select(EbayNamedOptionDto.From).ToList()
    };
}

public class UpdateListingStyleHintRequest
{
    public string? ListingStyleHint { get; set; }
}

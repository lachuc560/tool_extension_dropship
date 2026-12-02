using EbayManager.Api.Common.Errors;
using EbayManager.Api.Entities;

namespace EbayManager.Api.Features.Trending;

/// <summary>
/// ZIK chỉ giữ một phiên mỗi tài khoản: khi Minsu đăng nhập ZIK trên trình duyệt, máy chủ bị đẩy ra và tự nhường phiên
/// (<see cref="ZikConnection.SessionYieldUntil"/>). Trong lúc nhường, mọi job bỏ qua ZIK; quản trị bấm "Lấy lại phiên ngay" để giành lại sớm.
/// </summary>
public static class ZikYield
{
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    public static DateTimeOffset? ActiveUntil(ZikConnection connection, DateTimeOffset now) =>
        connection.SessionYieldUntil is { } until && until > now ? until : null;

    public static AppException Conflict(DateTimeOffset until) => new(409,
        $"Tài khoản ZIK đang được dùng trên trình duyệt — máy chủ nhường phiên tới {until.ToOffset(VietnamOffset):HH:mm} (giờ VN). Xong việc trên ZIK thì bấm \"Lấy lại phiên ngay\".",
        "zik_yielded");
}

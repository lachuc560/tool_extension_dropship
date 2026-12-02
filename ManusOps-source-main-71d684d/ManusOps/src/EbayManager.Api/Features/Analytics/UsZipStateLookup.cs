using System.Globalization;

namespace EbayManager.Api.Features.Analytics;

public sealed record UsState(string Code, string Name);

/// <summary>
/// Bảng tra tĩnh theo prefix ZIP ba số: 50 bang + Washington, D.C. (thủ đô có ZIP riêng, không thuộc bang nào —
/// nếu bỏ qua thì đơn giao về đó rơi vào "Không xác định" dù ZIP hợp lệ). Một số prefix biên có thể chứa điểm phát
/// của bang lân cận; báo cáo dùng bang chính của prefix vì hệ thống không lưu địa chỉ đầy đủ.
/// </summary>
public static class UsZipStateLookup
{
    private sealed record Range(int From, int To, UsState State);

    private static readonly Range[] Ranges =
    [
        Entry(5, 5, "NY", "New York"),
        Entry(10, 27, "MA", "Massachusetts"),
        Entry(28, 29, "RI", "Rhode Island"),
        Entry(30, 38, "NH", "New Hampshire"),
        Entry(39, 49, "ME", "Maine"),
        Entry(55, 55, "MA", "Massachusetts"),
        Entry(50, 59, "VT", "Vermont"),
        Entry(60, 69, "CT", "Connecticut"),
        Entry(70, 89, "NJ", "New Jersey"),
        Entry(100, 149, "NY", "New York"),
        Entry(150, 196, "PA", "Pennsylvania"),
        Entry(197, 199, "DE", "Delaware"),
        Entry(200, 200, "DC", "Washington, D.C."),
        Entry(201, 201, "VA", "Virginia"),
        Entry(202, 205, "DC", "Washington, D.C."),
        Entry(206, 219, "MD", "Maryland"),
        Entry(220, 246, "VA", "Virginia"),
        Entry(247, 268, "WV", "West Virginia"),
        Entry(270, 289, "NC", "North Carolina"),
        Entry(290, 299, "SC", "South Carolina"),
        Entry(300, 319, "GA", "Georgia"),
        Entry(320, 349, "FL", "Florida"),
        Entry(350, 369, "AL", "Alabama"),
        Entry(370, 385, "TN", "Tennessee"),
        Entry(386, 397, "MS", "Mississippi"),
        Entry(398, 399, "GA", "Georgia"),
        Entry(400, 427, "KY", "Kentucky"),
        Entry(430, 459, "OH", "Ohio"),
        Entry(460, 479, "IN", "Indiana"),
        Entry(480, 499, "MI", "Michigan"),
        Entry(500, 528, "IA", "Iowa"),
        Entry(530, 549, "WI", "Wisconsin"),
        Entry(550, 567, "MN", "Minnesota"),
        Entry(569, 569, "DC", "Washington, D.C."),
        Entry(570, 577, "SD", "South Dakota"),
        Entry(580, 588, "ND", "North Dakota"),
        Entry(590, 599, "MT", "Montana"),
        Entry(600, 629, "IL", "Illinois"),
        Entry(630, 658, "MO", "Missouri"),
        Entry(660, 679, "KS", "Kansas"),
        Entry(680, 693, "NE", "Nebraska"),
        Entry(700, 714, "LA", "Louisiana"),
        Entry(716, 729, "AR", "Arkansas"),
        Entry(733, 733, "TX", "Texas"),
        Entry(730, 749, "OK", "Oklahoma"),
        Entry(750, 799, "TX", "Texas"),
        Entry(800, 816, "CO", "Colorado"),
        Entry(820, 831, "WY", "Wyoming"),
        Entry(832, 838, "ID", "Idaho"),
        Entry(840, 847, "UT", "Utah"),
        Entry(850, 865, "AZ", "Arizona"),
        Entry(870, 884, "NM", "New Mexico"),
        Entry(885, 885, "TX", "Texas"),
        Entry(889, 898, "NV", "Nevada"),
        Entry(900, 961, "CA", "California"),
        Entry(967, 968, "HI", "Hawaii"),
        Entry(970, 979, "OR", "Oregon"),
        Entry(980, 994, "WA", "Washington"),
        Entry(995, 999, "AK", "Alaska")
    ];

    public static UsState? Resolve(string? postalCode)
    {
        if (string.IsNullOrWhiteSpace(postalCode))
        {
            return null;
        }

        var fiveDigits = new string(postalCode.Trim().Take(5).ToArray());
        if (fiveDigits.Length != 5 || fiveDigits.Any(character => !char.IsAsciiDigit(character)) ||
            !int.TryParse(fiveDigits[..3], NumberStyles.None, CultureInfo.InvariantCulture, out var prefix))
        {
            return null;
        }

        return Ranges.FirstOrDefault(range => prefix >= range.From && prefix <= range.To)?.State;
    }

    private static Range Entry(int from, int to, string code, string name) => new(from, to, new UsState(code, name));
}

using System.Text.Json;
using EbayManager.Api.Common.Errors;

namespace EbayManager.Api.Entities;

public class TeamPricingSetting
{
    public Guid TeamId { get; set; }
    public Team Team { get; set; } = null!;
    public decimal DefaultMarkupPercent { get; set; }
    public decimal? RoundTo { get; set; }
    /// <summary>JSON {"Walmart": -5, "Amazon": 10}: mức tăng/giảm riêng theo nguồn, thiếu nguồn thì dùng mức chung.</summary>
    public string SourceMarkupsJson { get; set; } = "{}";
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Dictionary<string, decimal> SourceMarkups()
    {
        try
        {
            var parsed = JsonSerializer.Deserialize<Dictionary<string, decimal>>(string.IsNullOrWhiteSpace(SourceMarkupsJson) ? "{}" : SourceMarkupsJson);
            return new Dictionary<string, decimal>(parsed ?? [], StringComparer.OrdinalIgnoreCase);
        }
        catch (JsonException)
        {
            // Dữ liệu hỏng không được chặn import; rơi về mức chung như team chưa cấu hình theo nguồn.
            return new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public decimal MarkupFor(string? source) =>
        source is not null && SourceMarkups().TryGetValue(source, out var markup) ? markup : DefaultMarkupPercent;

    public decimal CalculateSalePrice(decimal cost, string? source = null)
    {
        try
        {
            var price = cost * (1 + MarkupFor(source) / 100m);
            // Đuôi giá bám số nguyên trần: 12,73 và 13,00 đều thành 12,99 khi chọn .99.
            price = RoundTo is decimal ending
                ? decimal.Ceiling(price) - 1 + ending
                : decimal.Round(price, 2, MidpointRounding.AwayFromZero);
            // Giá vốn hợp lệ vẫn có thể vượt cột numeric(18,2) sau markup; báo lỗi trước khi ghi snapshot.
            if (price > 9999999999999999.99m) throw new OverflowException();
            return price;
        }
        catch (OverflowException)
        {
            throw new AppException(400, "Giá bán sau markup vượt giới hạn cho phép.", "validation_error",
                new Dictionary<string, string[]> { ["price"] = ["Giá bán sau markup vượt giới hạn cho phép."] });
        }
    }
}

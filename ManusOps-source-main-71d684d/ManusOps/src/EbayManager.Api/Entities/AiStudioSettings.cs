namespace EbayManager.Api.Entities;

/// <summary>
/// Cài đặt AI Studio (một dòng): dịch vụ AI viết chữ đang dùng (DeepSeek / OpenAI / Custom), model, hạn mức lệnh mỗi ngày.
/// Khóa API KHÔNG lưu ở đây — chỉ trong .env (DEEPSEEK_API_KEY / OPENAI_API_KEY / AI_API_KEY).
/// </summary>
public class AiStudioSettings
{
    public static readonly Guid SingletonId = new("a1570d10-0000-4000-8000-000000000001");

    public Guid Id { get; set; }
    public string TextProvider { get; set; } = "DeepSeek";
    public string? TextModel { get; set; }
    public int DailyTextLimit { get; set; } = 500;
    public DateOnly? TextCallsDate { get; set; }
    public int TextCallsToday { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

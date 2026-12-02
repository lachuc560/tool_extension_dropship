using EbayManager.Api.Common.Text;
using System.Text.RegularExpressions;

namespace EbayManager.Api.Integrations.Ai;

public class HeuristicAiTextClient : IAiTextClient
{
    public Task<System.Text.Json.JsonElement?> CompleteJsonAsync(string system, string user, double temperature, CancellationToken cancellationToken) =>
        Task.FromResult<System.Text.Json.JsonElement?>(null);

    private static readonly string[] Colors = ["Black", "White", "Red", "Blue", "Green", "Yellow", "Gray", "Brown", "Pink", "Purple", "Orange", "Silver", "Gold"];
    private static readonly string[] Materials = ["Cotton", "Leather", "Steel", "Plastic", "Wood", "Glass", "Aluminum", "Silicone", "Polyester", "Ceramic"];

    public Task<AiDescriptionSuggestion> SuggestDescriptionAsync(AiProductContext context, CancellationToken cancellationToken)
    {
        var title = MarketplaceTextGuard.Sanitize(context.Title);
        var source = MarketplaceTextGuard.Sanitize(context.Description);
        var body = string.IsNullOrWhiteSpace(source)
            ? $"{title}. Ready for everyday use. Please review specifications before buying."
            : source;
        if (!body.Contains(title, StringComparison.OrdinalIgnoreCase) && title.Length > 0)
        {
            body = $"{title}. {body}";
        }

        return Task.FromResult(new AiDescriptionSuggestion
        {
            Description = TrimTo(body, 4000),
            Warnings = ["Đây là đề xuất heuristic vì chưa cấu hình AI_API_KEY. Bạn vẫn phải đọc và lưu tay."],
            Source = "heuristic"
        });
    }

    public Task<AiAspectSuggestion> SuggestAspectsAsync(AiProductContext context, CancellationToken cancellationToken)
    {
        var blob = $"{context.Title} {context.Description} {string.Join(' ', context.AspectHints)}";
        var suggestions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var name in context.RequiredAspects.Concat(context.RecommendedAspects))
        {
            var value = Infer(name, blob, context);
            if (!string.IsNullOrWhiteSpace(value))
            {
                suggestions[name] = value;
            }
        }

        return Task.FromResult(new AiAspectSuggestion
        {
            Suggestions = suggestions,
            Warnings = ["Đề xuất heuristic; không bịa giá trị nếu không thấy trong dữ liệu sản phẩm."],
            Source = "heuristic"
        });
    }

    public Task<AiSeoSuggestion> SuggestSeoAsync(AiProductContext context, CancellationToken cancellationToken)
    {
        var title = MarketplaceTextGuard.Sanitize(context.Title);
        if (title.Length > 80) title = title[..80].Trim();
        var description = MarketplaceTextGuard.Sanitize(context.Description);
        if (string.IsNullOrWhiteSpace(description))
        {
            description = $"{title}. Clear details, ready to ship. Review size and material before purchase.";
        }

        return Task.FromResult(new AiSeoSuggestion
        {
            Title = title,
            Description = TrimTo(description, 4000),
            Warnings = ["Đây là đề xuất heuristic SEO vì chưa cấu hình AI_API_KEY. Bạn vẫn phải đọc và lưu tay."],
            Source = "heuristic"
        });
    }

    public Task<AiVariantSuggestion> SuggestListingVariantAsync(AiVariantContext context, CancellationToken cancellationToken)
    {
        var guard = new ListingVariantTextGuard(context.Title, context.Description, context.AspectHints);
        var sourceTitle = guard.Sanitize(context.Title);
        var sourceDescription = guard.Sanitize(context.Description);
        var used = context.UsedTitles.Append(context.Title).ToArray();
        AiVariantSuggestion? best = null;
        var bestOverlap = double.MaxValue;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var seed = unchecked(context.Seed + attempt);
            var random = new Random(seed);
            // Dấu phẩy, gạch và dấu nhân có thể thuộc kích thước/mã. Tiêu đề có số giữ nguyên cụm nguồn.
            var phrases = sourceTitle.Any(char.IsDigit) ? [sourceTitle] : Regex.Split(sourceTitle, @"[,|–]|\s+-\s+")
                .Where(p => !string.IsNullOrWhiteSpace(p)).OrderBy(_ => random.Next()).ToList();
            var hints = context.AspectHints.Select(h => h.Contains('=') ? h[(h.IndexOf('=') + 1)..].Trim() : "")
                .Where(h => h.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(_ => random.Next()).ToList();
            // Giữ nguyên token nguồn: số/ký hiệu lặp có thể là kích thước, không phải keyword trùng.
            var words = Regex.Split(string.Join(" ", phrases), @"\s+").Where(w => w.Length > 0).ToList();
            var titleWords = new List<string>();
            foreach (var word in words)
            {
                if (string.Join(" ", titleWords.Append(word)).Length > 80)
                {
                    if (words.Any(w => w.Any(char.IsDigit)))
                        throw new EbayManager.Api.Common.Errors.AppException(502, "Không thể rút gọn tiêu đề mà giữ nguyên dữ kiện số. Hãy nhập tay.", "ai_invalid_response");
                    break;
                }
                titleWords.Add(word);
            }
            foreach (var hint in hints.Take(1 + random.Next(2)))
            {
                var added = hint.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                // Chỉ bỏ lặp ở phần thêm; cụm số mới vẫn giữ thứ tự và số lần xuất hiện.
                if (!hint.Any(char.IsDigit)) added = added.Where(w => !titleWords.Contains(w, StringComparer.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                else if (string.Join(" ", titleWords).Contains(hint, StringComparison.OrdinalIgnoreCase)) continue;
                var candidate = seed % 2 == 0 ? added.Concat(titleWords).ToList() : titleWords.Concat(added).ToList();
                if (string.Join(" ", candidate).Length <= 80) titleWords = candidate;
            }
            var title = guard.Sanitize(string.Join(" ", titleWords));
            // Tách câu chỉ tại khoảng trắng sau dấu chấm để không tách số thập phân.
            var parts = Regex.Split(sourceDescription, @"(?<=[.!?])\s+|\r?\n+").Where(p => p.Length > 0).OrderBy(_ => random.Next()).ToList();
            var spec = string.Join(" · ", context.AspectHints);
            if (spec.Length > 0) parts.Insert(seed % 2 == 0 ? 0 : parts.Count, "Thông số: " + spec);
            var suggestion = new AiVariantSuggestion { Title = title, Description = guard.Sanitize(string.Join("\n\n", parts)), Seed = seed, Source = "heuristic" };
            var overlap = used.Max(t => TextSimilarity.WordOverlapPercent(title, t));
            // Nếu không ứng viên nào đạt ngưỡng, giữ bản của seed yêu cầu để các lần thử có cảnh báo vẫn tái lập được.
            if (best is null || overlap <= 70) { best = suggestion; bestOverlap = overlap; }
            if (overlap <= 70) break;
        }
        if (!string.IsNullOrWhiteSpace(context.StyleHint)) best!.Warnings.Add("Bộ đề xuất heuristic chưa dùng được gợi ý phong cách");
        if (bestOverlap > 70) best!.Warnings.Add($"Biến thể còn giống bản gốc {bestOverlap:0.##}%");
        return Task.FromResult(best!);
    }

    private static string? Infer(string name, string blob, AiProductContext context)
    {
        if (name.Equals("Brand", StringComparison.OrdinalIgnoreCase))
        {
            var existing = context.AspectHints.FirstOrDefault(h => h.StartsWith("Brand=", StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
            {
                return existing[(existing.IndexOf('=') + 1)..].Trim();
            }

            // Không đoán Brand từ chữ viết hoa đầu tiêu đề: bịa thương hiệu là rủi ro IP trên eBay. Không có dữ liệu → để trống.
            return null;
        }

        if (name.Equals("Type", StringComparison.OrdinalIgnoreCase) || name.Equals("Product Type", StringComparison.OrdinalIgnoreCase))
        {
            return context.Title.Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
        }

        if (name.Equals("Color", StringComparison.OrdinalIgnoreCase) || name.Equals("Colour", StringComparison.OrdinalIgnoreCase))
        {
            return Colors.FirstOrDefault(c => blob.Contains(c, StringComparison.OrdinalIgnoreCase));
        }

        if (name.Equals("Material", StringComparison.OrdinalIgnoreCase))
        {
            return Materials.FirstOrDefault(m => blob.Contains(m, StringComparison.OrdinalIgnoreCase));
        }

        var hint = context.AspectHints.FirstOrDefault(h => h.StartsWith(name + "=", StringComparison.OrdinalIgnoreCase));
        return hint?[(hint.IndexOf('=') + 1)..].Trim();
    }

    public Task<AiReplySuggestion> SuggestReplyAsync(AiReplyContext context, CancellationToken cancellationToken)
    {
        // Heuristic không bịa nội dung: chỉ soạn khung lịch sự xác nhận đã nhận tin — nhân viên điền phần trả lời thật.
        var item = string.IsNullOrWhiteSpace(context.ItemId) ? string.Empty : $" regarding item {context.ItemId}";
        var store = string.IsNullOrWhiteSpace(context.StoreName) ? "our store" : context.StoreName;
        var reply =
            $"Hi {context.BuyerUsername},\n\n" +
            $"Thank you for your message{item}. We have received it and are looking into this for you right now. " +
            "We will get back to you with a full answer as soon as possible.\n\n" +
            $"Best regards,\n{store}";
        return Task.FromResult(new AiReplySuggestion { Reply = reply, Source = "heuristic" });
    }

    private static string TrimTo(string value, int max) =>
        value.Length <= max ? value : value[..max].Trim();
}

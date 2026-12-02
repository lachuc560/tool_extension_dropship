using System.Text.Json;
using System.Text.RegularExpressions;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.AiStudio;

/// <summary>Một lớp của template: ô ảnh sản phẩm / chữ (badge) / hình / ảnh từ thư viện. Tọa độ theo khung 1600×1600.</summary>
public record MockupLayer(
    string Id,
    string Type,
    double X,
    double Y,
    double Width,
    double Height,
    double Rotation = 0,
    double Opacity = 1,
    bool Visible = true,
    bool Locked = false,
    string? Name = null,
    string? Text = null,
    string? FontFamily = null,
    double? FontSize = null,
    int? FontWeight = null,
    string? Fill = null,
    string? Align = null,
    string? Background = null,
    double? Radius = null,
    double? Padding = null,
    string? Shape = null,
    string? Stroke = null,
    double? StrokeWidth = null,
    string? Src = null);

public record MockupDesign(int Version, string Background, IReadOnlyList<MockupLayer> Layers);

/// <summary>Kiểm thiết kế template do trình duyệt gửi (không tin dữ liệu): kích thước, số lớp, đúng một ô sản phẩm, màu, font, ảnh chỉ từ /media của app.</summary>
public static partial class MockupDesignRules
{
    public const int Canvas = 1600;
    public const int MaxLayers = 40;
    public const int MaxJsonBytes = 64_000;
    public static readonly string[] Fonts = ["Inter", "Montserrat", "Poppins", "Roboto Condensed", "Bebas Neue", "Oswald"];
    private static readonly string[] Types = ["product", "text", "shape", "image"];
    private static readonly string[] Shapes = ["rect", "ellipse", "ribbon"];
    private static readonly string[] Aligns = ["left", "center", "right"];
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [GeneratedRegex("^#([0-9a-fA-F]{6}|[0-9a-fA-F]{8})$")]
    private static partial Regex Color();

    [GeneratedRegex("^[A-Za-z0-9_-]{1,40}$")]
    private static partial Regex LayerId();

    public static MockupDesign Parse(JsonElement? design)
    {
        if (design is not { ValueKind: JsonValueKind.Object } element) throw Invalid("Thiếu thiết kế template.");
        var raw = element.GetRawText();
        if (raw.Length > MaxJsonBytes) throw Invalid("Template quá lớn (tối đa 64 KB).");
        MockupDesign? parsed;
        try
        {
            parsed = JsonSerializer.Deserialize<MockupDesign>(raw, Json);
        }
        catch (JsonException)
        {
            throw Invalid("Thiết kế template không đọc được.");
        }

        if (parsed is null) throw Invalid("Thiết kế template không đọc được.");
        Validate(parsed);
        return parsed with { Version = 1 };
    }

    public static void Validate(MockupDesign design)
    {
        if (!Color().IsMatch(design.Background ?? "")) throw Invalid("Màu nền phải dạng #RRGGBB.");
        if (design.Layers is null || design.Layers.Count == 0 || design.Layers.Count > MaxLayers || design.Layers.Any(l => l is null))
        {
            throw Invalid($"Template cần 1–{MaxLayers} lớp.");
        }

        if (design.Layers.Count(l => l.Type == "product") != 1) throw Invalid("Template cần đúng một ô ảnh sản phẩm.");
        if (design.Layers.Select(l => l.Id).Distinct().Count() != design.Layers.Count) throw Invalid("Mã lớp bị trùng.");
        foreach (var layer in design.Layers)
        {
            if (!LayerId().IsMatch(layer.Id ?? "") || !Types.Contains(layer.Type)) throw Invalid("Lớp không hợp lệ.");
            if (!Finite(layer.X, -Canvas, 2 * Canvas) || !Finite(layer.Y, -Canvas, 2 * Canvas)
                || !Finite(layer.Width, 1, 3 * Canvas) || !Finite(layer.Height, 1, 3 * Canvas)
                || !Finite(layer.Rotation, -360, 360) || !Finite(layer.Opacity, 0, 1))
            {
                throw Invalid($"Lớp {layer.Name ?? layer.Id}: vị trí / kích thước ngoài khung.");
            }

            if (layer.Name is { Length: > 60 }) throw Invalid("Tên lớp tối đa 60 ký tự.");
            foreach (var color in new[] { layer.Fill, layer.Background, layer.Stroke })
            {
                if (color is not null && !Color().IsMatch(color)) throw Invalid("Màu phải dạng #RRGGBB.");
            }

            if (layer.Radius is { } radius && !Finite(radius, 0, Canvas)) throw Invalid("Bo góc ngoài khoảng.");
            if (layer.Padding is { } padding && !Finite(padding, 0, Canvas / 2)) throw Invalid("Đệm ngoài khoảng.");
            if (layer.StrokeWidth is { } stroke && !Finite(stroke, 0, 200)) throw Invalid("Độ dày viền ngoài khoảng.");
            switch (layer.Type)
            {
                case "text":
                    if (string.IsNullOrWhiteSpace(layer.Text) || layer.Text.Length > 200) throw Invalid("Chữ cần 1–200 ký tự.");
                    if (!Fonts.Contains(layer.FontFamily)) throw Invalid($"Font chỉ chọn: {string.Join(", ", Fonts)}.");
                    if (layer.FontSize is not { } size || !Finite(size, 8, 600)) throw Invalid("Cỡ chữ 8–600.");
                    if (layer.FontWeight is not (400 or 500 or 600 or 700 or 800 or 900)) throw Invalid("Độ đậm chữ không hợp lệ.");
                    if (layer.Align is not null && !Aligns.Contains(layer.Align)) throw Invalid("Căn chữ không hợp lệ.");
                    break;
                case "shape":
                    if (!Shapes.Contains(layer.Shape)) throw Invalid("Hình chỉ chọn chữ nhật, tròn hoặc ruy băng.");
                    break;
                case "image":
                    // Chỉ URL tương đối "/media/…" của chính app (host lạ: canvas bị khóa khi xuất, host lạ thấy IP người xem).
                    if (Integrations.Media.FileMediaStore.RelativeFromUrl(layer.Src) is not { } relative
                        || !(relative.StartsWith("assets/", StringComparison.Ordinal) || relative.StartsWith("templates/", StringComparison.Ordinal)))
                    {
                        throw Invalid("Ảnh trong template phải lấy từ thư viện ảnh của app.");
                    }

                    break;
            }
        }
    }

    public static bool HasOverlay(MockupDesign design) => design.Layers.Any(l => l.Visible && l.Type != "product");

    public static string Serialize(MockupDesign design) => JsonSerializer.Serialize(design, Json);

    private static bool Finite(double value, double min, double max) => double.IsFinite(value) && value >= min && value <= max;

    private static AppException Invalid(string message) =>
        new(400, message, "validation_error", new Dictionary<string, string[]> { ["design"] = [message] });
}

/// <summary>6 template có sẵn (nền trắng studio; một số có badge nhỏ) — tạo một lần khi khởi động, mã cố định.</summary>
public static class MockupSeed
{
    private static MockupLayer Product(double margin = 110) => new("product", "product", margin, margin, MockupDesignRules.Canvas - 2 * margin, MockupDesignRules.Canvas - 2 * margin, Name: "Ảnh sản phẩm");

    private static MockupLayer Badge(string id, string text, double x, double y, double w, double h, string background, string fill = "#FFFFFF", double radius = 999,
        double fontSize = 58, string font = "Montserrat") =>
        new(id, "text", x, y, w, h, Name: text, Text: text, FontFamily: font, FontSize: fontSize, FontWeight: 800, Fill: fill, Align: "center",
            Background: background, Radius: Math.Min(radius, h / 2), Padding: 20);

    public static readonly IReadOnlyList<(Guid Id, string Name, string Tags, MockupDesign Design, bool IsDefault)> BuiltIns =
    [
        (new Guid("6d0c4a10-0000-4000-8000-000000000001"), "Trắng trơn", "nền trắng, không chữ",
            new MockupDesign(1, "#FFFFFF", [Product()]), true),
        (new Guid("6d0c4a10-0000-4000-8000-000000000002"), "Badge Free Shipping", "badge, góc trên",
            new MockupDesign(1, "#FFFFFF", [Product(140), Badge("badge", "FREE SHIPPING", 60, 60, 560, 120, "#D7263D")]), false),
        (new Guid("6d0c4a10-0000-4000-8000-000000000003"), "Ruy băng Fast & Free", "ruy băng, góc phải",
            new MockupDesign(1, "#FFFFFF",
            [
                Product(140),
                new MockupLayer("ribbon", "shape", 1040, 70, 500, 130, Name: "Ruy băng", Shape: "ribbon", Fill: "#111827"),
                Badge("ribbon-text", "FAST & FREE", 1040, 70, 460, 130, "#11182700", fontSize: 54)
            ]), false),
        (new Guid("6d0c4a10-0000-4000-8000-000000000004"), "Badge tròn Best Seller", "badge tròn",
            new MockupDesign(1, "#FFFFFF",
            [
                Product(140),
                new MockupLayer("circle", "shape", 1220, 60, 320, 320, Name: "Vòng tròn", Shape: "ellipse", Fill: "#F59E0B"),
                Badge("circle-text", "BEST SELLER", 1240, 120, 280, 200, "#F59E0B00", "#111827", fontSize: 56, font: "Oswald")
            ]), false),
        (new Guid("6d0c4a10-0000-4000-8000-000000000005"), "Thanh chữ dưới", "thanh dưới",
            new MockupDesign(1, "#FFFFFF",
            [
                new MockupLayer("product", "product", 120, 80, 1360, 1260, Name: "Ảnh sản phẩm"),
                Badge("bar", "Fast US Shipping · 30-Day Returns", 0, 1440, 1600, 160, "#0F766E", radius: 0, fontSize: 60, font: "Inter")
            ]), false),
        (new Guid("6d0c4a10-0000-4000-8000-000000000006"), "Viền mảnh", "viền",
            new MockupDesign(1, "#FFFFFF",
            [
                new MockupLayer("frame", "shape", 30, 30, 1540, 1540, Name: "Viền", Shape: "rect", Fill: "#FFFFFF", Stroke: "#E5E7EB", StrokeWidth: 12, Radius: 40),
                Product(130)
            ]), false)
    ];

    public static async Task EnsureAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var existing = await db.MockupTemplates.Where(t => t.IsBuiltIn).Select(t => t.Id).ToListAsync(cancellationToken);
        var anyDefault = await db.MockupTemplates.AnyAsync(t => t.IsDefault && t.DeletedAt == null, cancellationToken);
        foreach (var (id, name, tags, design, isDefault) in BuiltIns.Where(b => !existing.Contains(b.Id)))
        {
            MockupDesignRules.Validate(design);
            db.MockupTemplates.Add(new MockupTemplate
            {
                Id = id,
                Name = name,
                Tags = tags,
                DesignJson = MockupDesignRules.Serialize(design),
                IsBuiltIn = true,
                IsDefault = isDefault && !anyDefault,
                HasOverlay = MockupDesignRules.HasOverlay(design)
            });
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}

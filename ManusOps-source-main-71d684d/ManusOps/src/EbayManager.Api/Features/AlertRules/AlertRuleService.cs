using System.Text.Json;
using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.AlertRules;

public record AlertEventOptionDto(
    string Key,
    string Label,
    string Description,
    string ThresholdKind,
    int? DefaultThreshold,
    string DefaultTemplate);

public record AlertChannelOptionDto(string Key, string Label, string Description);

public class AlertRuleOptionsDto
{
    public IReadOnlyList<AlertEventOptionDto> Events { get; init; } = [];
    public IReadOnlyList<AlertChannelOptionDto> Channels { get; init; } = [];
}

public class AlertRuleDto
{
    public Guid Id { get; set; }
    public Guid TeamId { get; set; }
    public string EventKey { get; set; } = string.Empty;
    public string EventLabel { get; set; } = string.Empty;
    public string EventDescription { get; set; } = string.Empty;
    public bool IsEngineSupported { get; set; }
    public string ThresholdKind { get; set; } = "None";
    public int? ThresholdHours { get; set; }
    public int? ThresholdCount { get; set; }
    public string Channel { get; set; } = nameof(AlertChannel.InApp);
    public string ChannelLabel { get; set; } = string.Empty;
    public string Template { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public class SaveAlertRuleRequest
{
    public Guid? TeamId { get; set; }
    public string EventKey { get; set; } = string.Empty;
    public int? ThresholdHours { get; set; }
    public int? ThresholdCount { get; set; }
    public string Channel { get; set; } = nameof(AlertChannel.InApp);
    public string? Template { get; set; }
    public bool IsActive { get; set; } = true;
}

public static class AlertRuleCatalog
{
    private static readonly HashSet<string> EngineSupportedEvents =
    [
        "order.overdue",
        "shop.disconnected",
        "shop.sync_failed",
        "token.expiring",
        "listing.push_failed",
        "chat.sla_breach"
    ];

    public static readonly IReadOnlyList<AlertEventOptionDto> Events =
    [
        new("order.overdue", "Đơn quá hạn xử lý", "Đơn chưa được xử lý sau thời gian đã chọn.", "Hours", 24,
            "Đơn {{order_id}} của {{shop_name}} đã quá hạn {{threshold_hours}} giờ. Mở đơn: {{url}}"),
        new("return.open", "Yêu cầu trả hàng mới", "Khách mở yêu cầu trả hàng trên eBay.", "None", null,
            "Có yêu cầu trả hàng mới cho đơn {{order_id}} tại {{shop_name}}. Mở xử lý: {{url}}"),
        new("dispute.open", "Tranh chấp mới", "eBay ghi nhận case hoặc payment dispute mới.", "None", null,
            "Có tranh chấp mới cho đơn {{order_id}} tại {{shop_name}}. Hạn phản hồi: {{deadline}}. {{url}}"),
        new("shop.disconnected", "Cửa hàng mất kết nối", "OAuth hết hiệu lực hoặc cửa hàng cần kết nối lại.", "None", null,
            "Cửa hàng {{shop_name}} đã mất kết nối eBay. Kết nối lại: {{url}}"),
        new("shop.sync_failed", "Đồng bộ cửa hàng lỗi", "Một cửa hàng đồng bộ lỗi liên tiếp đến ngưỡng.", "Count", 3,
            "Cửa hàng {{shop_name}} đồng bộ lỗi {{threshold_count}} lần liên tiếp. Kiểm tra: {{url}}"),
        new("token.expiring", "Kết nối eBay sắp hết hạn", "Kết nối eBay (refresh token) sắp hết hạn, cần kết nối lại cửa hàng sớm.", "Hours", 168,
            "Token của {{shop_name}} sẽ hết hạn trong {{threshold_hours}} giờ. Kết nối lại: {{url}}"),
        new("listing.push_failed", "Listing lỗi hàng loạt", "Số listing push lỗi trong một đợt đạt đến ngưỡng.", "Count", 10,
            "Có {{threshold_count}} listing push lỗi tại {{shop_name}}. Xem danh sách lỗi: {{url}}"),
        new("chat.sla_breach", "Chat sắp trễ SLA", "Hội thoại chưa trả lời đã chạm ngưỡng SLA.", "Hours", 2,
            "Tin nhắn của {{buyer_name}} tại {{shop_name}} sắp trễ SLA. Trả lời ngay: {{url}}")
    ];

    public static readonly IReadOnlyList<AlertChannelOptionDto> Channels =
    [
        new(nameof(AlertChannel.InApp), "Thông báo trên website", "Hiển thị trong chuông thông báo và nhật ký vận hành của hệ thống.")
    ];

    public static AlertEventOptionDto? FindEvent(string key) =>
        Events.FirstOrDefault(item => item.Key.Equals(key, StringComparison.OrdinalIgnoreCase));

    public static bool IsEngineSupported(string key) => EngineSupportedEvents.Contains(key);

    public static string ChannelLabel(AlertChannel channel) =>
        channel == AlertChannel.InApp ? "Thông báo trên website" : channel.ToString();
}

public class AlertRuleService
{
    private readonly AppDbContext _db;

    public AlertRuleService(AppDbContext db)
    {
        _db = db;
    }

    public AlertRuleOptionsDto Options() => new()
    {
        Events = AlertRuleCatalog.Events,
        Channels = AlertRuleCatalog.Channels
    };

    public async Task<IReadOnlyList<AlertRuleDto>> ListAsync(User actor, Guid? teamId, CancellationToken cancellationToken)
    {
        var query = Visible(actor).AsNoTracking();
        if (teamId is Guid requestedTeamId)
        {
            EnsureTeamAccess(actor, requestedTeamId);
            query = query.Where(rule => rule.TeamId == requestedTeamId);
        }

        var rules = await query
            .OrderByDescending(rule => rule.IsActive)
            .ThenBy(rule => rule.EventKey)
            .ThenBy(rule => rule.Channel)
            .ToListAsync(cancellationToken);

        return rules.Select(ToDto).ToList();
    }

    public async Task<AlertRuleDto> GetAsync(User actor, Guid id, CancellationToken cancellationToken)
    {
        var rule = await Visible(actor).AsNoTracking().FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        return rule is null
            ? throw new AppException(404, "Không tìm thấy quy tắc cảnh báo.", "not_found")
            : ToDto(rule);
    }

    public async Task<AlertRuleDto> CreateAsync(User actor, SaveAlertRuleRequest request, CancellationToken cancellationToken)
    {
        var teamId = ResolveTeamId(actor, request.TeamId);
        await EnsureTeamExistsAsync(teamId, cancellationToken);
        var values = Validate(request);

        var duplicate = await _db.AlertRules.AnyAsync(rule =>
            rule.TeamId == teamId && rule.EventKey == values.Event.Key && rule.Channel == values.Channel,
            cancellationToken);
        if (duplicate)
        {
            throw new AppException(409, "Kênh này đã có quy tắc cho cùng sự kiện.", "duplicate_alert_rule",
                new Dictionary<string, string[]> { ["channel"] = ["Chọn kênh khác hoặc sửa quy tắc hiện có."] });
        }

        var now = DateTimeOffset.UtcNow;
        var rule = new AlertRule
        {
            Id = Guid.NewGuid(),
            TeamId = teamId,
            EventKey = values.Event.Key,
            ThresholdHours = values.ThresholdHours,
            ThresholdCount = values.ThresholdCount,
            Channel = values.Channel,
            Template = values.Template,
            IsActive = request.IsActive,
            CreatedAt = now,
            UpdatedAt = now
        };
        _db.AlertRules.Add(rule);
        _db.AuditLogs.Add(Audit(actor.Id, "alert_rule.create", rule.Id, new
        {
            rule.TeamId,
            rule.EventKey,
            Channel = rule.Channel.ToString(),
            rule.ThresholdHours,
            rule.ThresholdCount,
            rule.IsActive
        }));
        await _db.SaveChangesAsync(cancellationToken);
        return ToDto(rule);
    }

    public async Task<AlertRuleDto> UpdateAsync(User actor, Guid id, SaveAlertRuleRequest request, CancellationToken cancellationToken)
    {
        var rule = await Visible(actor).FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (rule is null)
        {
            throw new AppException(404, "Không tìm thấy quy tắc cảnh báo.", "not_found");
        }

        if (request.TeamId is Guid requestedTeamId && requestedTeamId != rule.TeamId)
        {
            throw new AppException(400, "Không thể chuyển quy tắc sang team khác.", "validation_error",
                new Dictionary<string, string[]> { ["teamId"] = ["Hãy tạo quy tắc mới trong team đích."] });
        }

        var values = Validate(request);
        var duplicate = await _db.AlertRules.AnyAsync(item =>
            item.Id != rule.Id && item.TeamId == rule.TeamId && item.EventKey == values.Event.Key && item.Channel == values.Channel,
            cancellationToken);
        if (duplicate)
        {
            throw new AppException(409, "Kênh này đã có quy tắc cho cùng sự kiện.", "duplicate_alert_rule",
                new Dictionary<string, string[]> { ["channel"] = ["Chọn kênh khác hoặc sửa quy tắc hiện có."] });
        }

        var before = new
        {
            rule.EventKey,
            Channel = rule.Channel.ToString(),
            rule.ThresholdHours,
            rule.ThresholdCount,
            rule.Template,
            rule.IsActive
        };
        rule.EventKey = values.Event.Key;
        rule.ThresholdHours = values.ThresholdHours;
        rule.ThresholdCount = values.ThresholdCount;
        rule.Channel = values.Channel;
        rule.Template = values.Template;
        rule.IsActive = request.IsActive;
        rule.UpdatedAt = DateTimeOffset.UtcNow;

        _db.AuditLogs.Add(Audit(actor.Id, "alert_rule.update", rule.Id, new
        {
            Before = before,
            After = new
            {
                rule.EventKey,
                Channel = rule.Channel.ToString(),
                rule.ThresholdHours,
                rule.ThresholdCount,
                rule.Template,
                rule.IsActive
            }
        }));
        await _db.SaveChangesAsync(cancellationToken);
        return ToDto(rule);
    }

    public async Task DeleteAsync(User actor, Guid id, CancellationToken cancellationToken)
    {
        var rule = await Visible(actor).FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (rule is null)
        {
            throw new AppException(404, "Không tìm thấy quy tắc cảnh báo.", "not_found");
        }

        _db.AlertRules.Remove(rule);
        _db.AuditLogs.Add(Audit(actor.Id, "alert_rule.delete", rule.Id, new
        {
            rule.TeamId,
            rule.EventKey,
            Channel = rule.Channel.ToString(),
            rule.IsActive
        }));
        await _db.SaveChangesAsync(cancellationToken);
    }

    private IQueryable<AlertRule> Visible(User actor)
    {
        var query = _db.AlertRules.AsQueryable();
        if (actor.Role == UserRole.SystemAdmin)
        {
            return query;
        }

        return actor.TeamId is Guid teamId ? query.Where(rule => rule.TeamId == teamId) : query.Where(_ => false);
    }

    private static Guid ResolveTeamId(User actor, Guid? requestedTeamId)
    {
        var teamId = requestedTeamId ?? actor.TeamId
            ?? throw new AppException(400, "Chọn team trước khi tạo quy tắc.", "validation_error",
                new Dictionary<string, string[]> { ["teamId"] = ["Chọn team."] });
        EnsureTeamAccess(actor, teamId);
        return teamId;
    }

    private static void EnsureTeamAccess(User actor, Guid teamId)
    {
        if (!AccessRules.CanAccessTeam(actor, teamId))
        {
            throw new AppException(403, "Bạn không có quyền quản lý cảnh báo của team này.", "forbidden");
        }
    }

    private async Task EnsureTeamExistsAsync(Guid teamId, CancellationToken cancellationToken)
    {
        if (!await _db.Teams.AnyAsync(team => team.Id == teamId && team.IsActive, cancellationToken))
        {
            throw new AppException(400, "Team không tồn tại hoặc đã bị vô hiệu hóa.", "validation_error",
                new Dictionary<string, string[]> { ["teamId"] = ["Team không hợp lệ."] });
        }
    }

    private static (AlertEventOptionDto Event, AlertChannel Channel, int? ThresholdHours, int? ThresholdCount, string Template)
        Validate(SaveAlertRuleRequest request)
    {
        var eventKey = request.EventKey?.Trim() ?? string.Empty;
        var alertEvent = AlertRuleCatalog.FindEvent(eventKey);
        if (alertEvent is null)
        {
            throw new AppException(400, "Sự kiện cảnh báo không hợp lệ.", "validation_error",
                new Dictionary<string, string[]> { ["eventKey"] = ["Chọn một sự kiện trong danh sách hỗ trợ."] });
        }

        if (!Enum.TryParse<AlertChannel>(request.Channel, true, out var channel) || channel != AlertChannel.InApp)
        {
            throw new AppException(400, "Kênh cảnh báo không hợp lệ.", "validation_error",
                new Dictionary<string, string[]> { ["channel"] = ["Hiện chỉ hỗ trợ thông báo trực tiếp trên website."] });
        }

        int? thresholdHours = null;
        int? thresholdCount = null;
        if (alertEvent.ThresholdKind == "Hours")
        {
            thresholdHours = request.ThresholdHours;
            if (thresholdHours is < 1 or > 8760)
            {
                throw new AppException(400, "Ngưỡng thời gian phải từ 1 đến 8.760 giờ.", "validation_error",
                    new Dictionary<string, string[]> { ["thresholdHours"] = ["Nhập từ 1 đến 8.760 giờ."] });
            }
        }
        else if (alertEvent.ThresholdKind == "Count")
        {
            thresholdCount = request.ThresholdCount;
            if (thresholdCount is < 1 or > 10000)
            {
                throw new AppException(400, "Ngưỡng số lượng phải từ 1 đến 10.000.", "validation_error",
                    new Dictionary<string, string[]> { ["thresholdCount"] = ["Nhập từ 1 đến 10.000."] });
            }
        }

        var template = string.IsNullOrWhiteSpace(request.Template) ? alertEvent.DefaultTemplate : request.Template.Trim();
        if (template.Length > 4000)
        {
            throw new AppException(400, "Mẫu thông báo tối đa 4.000 ký tự.", "validation_error",
                new Dictionary<string, string[]> { ["template"] = ["Rút gọn mẫu thông báo."] });
        }

        return (alertEvent, channel, thresholdHours, thresholdCount, template);
    }

    private static AlertRuleDto ToDto(AlertRule rule)
    {
        var alertEvent = AlertRuleCatalog.FindEvent(rule.EventKey);
        return new AlertRuleDto
        {
            Id = rule.Id,
            TeamId = rule.TeamId,
            EventKey = rule.EventKey,
            EventLabel = alertEvent?.Label ?? rule.EventKey,
            EventDescription = alertEvent?.Description ?? "Sự kiện tùy chỉnh.",
            IsEngineSupported = AlertRuleCatalog.IsEngineSupported(rule.EventKey),
            ThresholdKind = alertEvent?.ThresholdKind ?? "None",
            ThresholdHours = rule.ThresholdHours,
            ThresholdCount = rule.ThresholdCount,
            Channel = rule.Channel.ToString(),
            ChannelLabel = AlertRuleCatalog.ChannelLabel(rule.Channel),
            Template = rule.Template,
            IsActive = rule.IsActive,
            CreatedAt = rule.CreatedAt,
            UpdatedAt = rule.UpdatedAt
        };
    }

    private static AuditLog Audit(Guid actorId, string action, Guid ruleId, object metadata) => new()
    {
        Id = Guid.NewGuid(),
        ActorUserId = actorId,
        Action = action,
        EntityType = nameof(AlertRule),
        EntityId = ruleId.ToString(),
        MetadataJson = JsonSerializer.Serialize(metadata),
        CreatedAt = DateTimeOffset.UtcNow
    };
}

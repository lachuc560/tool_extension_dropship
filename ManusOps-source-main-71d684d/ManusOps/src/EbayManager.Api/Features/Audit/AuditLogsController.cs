using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Audit;

public record AuditLogDto(
    Guid Id,
    Guid? ActorUserId,
    string ActorName,
    string Action,
    string ActionLabel,
    string EntityType,
    string? EntityId,
    string? TargetUrl,
    string? MetadataJson,
    DateTimeOffset CreatedAt);

public record AuditLogPageDto(IReadOnlyList<AuditLogDto> Items, int Total, int Page, int PageSize);

[ApiController]
[Route("api/audit-logs")]
[Authorize(Roles = $"{nameof(UserRole.SystemAdmin)},{nameof(UserRole.TeamAdmin)}")]
public class AuditLogsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly CurrentUserService _currentUser;

    public AuditLogsController(AppDbContext db, CurrentUserService currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    [HttpGet]
    public async Task<ActionResult<AuditLogPageDto>> List(
        [FromQuery] Guid? teamId,
        [FromQuery] Guid? userId,
        [FromQuery] string? action,
        [FromQuery] string? entityType,
        [FromQuery] string? entityId,
        [FromQuery] DateTimeOffset? from,
        [FromQuery] DateTimeOffset? to,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        var effectiveTeamId = actor.Role == UserRole.SystemAdmin ? teamId : actor.TeamId;
        if (actor.Role != UserRole.SystemAdmin && teamId is Guid requestedTeamId && requestedTeamId != actor.TeamId)
        {
            throw new AppException(403, "Bạn không có quyền xem nhật ký của team này.", "forbidden");
        }

        var query = _db.AuditLogs.AsNoTracking().AsQueryable();
        if (effectiveTeamId is Guid scopedTeamId)
        {
            query = query.Where(log => log.ActorUserId != null && _db.Users.Any(user =>
                user.Id == log.ActorUserId && user.TeamId == scopedTeamId));
        }
        else if (actor.Role != UserRole.SystemAdmin)
        {
            query = query.Where(_ => false);
        }

        if (userId is Guid requestedUserId)
        {
            if (effectiveTeamId is Guid scopedTeam
                && !await _db.Users.AnyAsync(user => user.Id == requestedUserId && user.TeamId == scopedTeam, cancellationToken))
            {
                throw new AppException(400, "Thành viên không thuộc team đang xem.", "validation_error");
            }

            query = query.Where(log => log.ActorUserId == requestedUserId);
        }

        if (!string.IsNullOrWhiteSpace(action))
        {
            var actionNeedle = action.Trim().ToLowerInvariant();
            query = query.Where(log => log.Action.ToLower().Contains(actionNeedle));
        }

        if (!string.IsNullOrWhiteSpace(entityType))
        {
            var type = entityType.Trim();
            query = query.Where(log => log.EntityType == type);
        }

        if (!string.IsNullOrWhiteSpace(entityId))
        {
            var idNeedle = entityId.Trim().ToLowerInvariant();
            query = query.Where(log => log.EntityId != null && log.EntityId.ToLower().Contains(idNeedle));
        }

        if (from is not null) query = query.Where(log => log.CreatedAt >= from);
        if (to is not null) query = query.Where(log => log.CreatedAt <= to);

        var safePage = Math.Max(1, page);
        var safePageSize = Math.Clamp(pageSize, 10, 100);
        var total = await query.CountAsync(cancellationToken);
        var rows = await query
            .OrderByDescending(log => log.CreatedAt)
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .Select(log => new
            {
                Log = log,
                ActorName = _db.Users.Where(user => user.Id == log.ActorUserId)
                    .Select(user => user.DisplayName)
                    .FirstOrDefault()
            })
            .ToListAsync(cancellationToken);

        var items = rows.Select(row => new AuditLogDto(
            row.Log.Id,
            row.Log.ActorUserId,
            row.ActorName ?? "Hệ thống",
            row.Log.Action,
            ActionLabel(row.Log.Action),
            row.Log.EntityType,
            row.Log.EntityId,
            TargetUrl(row.Log.EntityType, row.Log.EntityId),
            row.Log.MetadataJson,
            row.Log.CreatedAt)).ToList();
        return Ok(new AuditLogPageDto(items, total, safePage, safePageSize));
    }

    private static string ActionLabel(string action) => action switch
    {
        "ebay.connect" => "Kết nối cửa hàng",
        "ebay.reconnect" => "Kết nối lại cửa hàng",
        "ebay.disconnect" => "Gỡ kết nối cửa hàng",
        "ebay.rename" => "Đổi tên cửa hàng",
        "ebay.assign" => "Phân công cửa hàng",
        "listing.create" => "Tạo listing",
        "listing.publish" => "Đăng listing",
        "listing.revise" => "Sửa listing",
        "listing.end" => "Kết thúc listing",
        "order.pipeline" => "Đổi quy trình đơn",
        "order.assign" => "Phân công đơn",
        "conversation.assign" => "Phân công hội thoại",
        "conversation.state" => "Đổi trạng thái hội thoại",
        "conversation.note" => "Thêm ghi chú nội bộ",
        "task.create" => "Tạo công việc",
        "task.update" => "Cập nhật công việc",
        "alert_rule.create" => "Tạo quy tắc cảnh báo",
        "alert_rule.update" => "Sửa quy tắc cảnh báo",
        "alert_rule.delete" => "Xóa quy tắc cảnh báo",
        "product.bulk_price" => "Đổi giá hàng loạt",
        "product.bulk_text" => "Thay văn bản hàng loạt",
        _ => action.Replace('.', ' ')
    };

    private static string? TargetUrl(string entityType, string? entityId)
    {
        if (string.IsNullOrWhiteSpace(entityId)) return null;
        return entityType switch
        {
            nameof(EbayOrder) => $"/orders/{entityId}",
            nameof(Listing) => $"/listings/{entityId}",
            nameof(Product) => $"/products/{entityId}",
            nameof(Conversation) => $"/inbox?conversationId={entityId}",
            nameof(EbayAccount) => $"/ebay-accounts?shopId={entityId}",
            nameof(WorkTask) => "/my-work",
            nameof(AlertRule) => "/settings/notifications",
            nameof(CogsEntry) => "/finance/cogs",
            nameof(SettlementTransaction) => "/finance",
            nameof(User) => "/users",
            nameof(Team) => "/teams",
            _ => null
        };
    }
}

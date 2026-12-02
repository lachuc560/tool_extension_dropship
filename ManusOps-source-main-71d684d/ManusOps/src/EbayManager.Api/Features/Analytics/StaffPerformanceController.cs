using System.Text.Json;
using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Analytics;

public class StaffPerformanceDto
{
    public Guid UserId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public int OrdersAssigned { get; set; }
    public int OrdersShipped { get; set; }
    /// <summary>Giờ trung bình từ lúc đặt đơn tới lúc user chuyển "Đã gửi NCC" — null khi chưa có dữ liệu.</summary>
    public double? AvgProcessHours { get; set; }
    public int ChatsReplied { get; set; }
    /// <summary>Giờ phản hồi trung bình (tin khách → tin trả lời của user) — null khi chưa có dữ liệu.</summary>
    public double? AvgReplyHours { get; set; }
    public decimal RevenueManaged { get; set; }
    /// <summary>Listing người này tạo trong kỳ.</summary>
    public int ListingsCreated { get; set; }
    /// <summary>Đơn trong kỳ của listing do người này tạo (ghi công theo người làm listing, xem ListingAttribution).</summary>
    public int ListingOrders { get; set; }
    public decimal ListingRevenue { get; set; }
}

/// <summary>Báo cáo nhân viên: từng người + phần đơn chưa nối được về người làm listing (độ phủ ghi công).</summary>
public class StaffPerformanceReportDto
{
    public IReadOnlyList<StaffPerformanceDto> Rows { get; set; } = [];
    /// <summary>Tổng đơn trong kỳ thuộc các cửa hàng người xem thấy.</summary>
    public int Orders { get; set; }
    public int UnattributedOrders { get; set; }
    public decimal UnattributedRevenue { get; set; }
}

/// <summary>
/// Hiệu suất nhân viên — mọi con số tính từ dữ liệu thật (audit pipeline, tin nhắn, đơn của listing do họ làm, đơn của shop được gán).
/// Employee không xem được (thông tin quản lý).
/// </summary>
[ApiController]
[Route("api/analytics/staff")]
[Authorize]
public class StaffPerformanceController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly CurrentUserService _currentUser;

    public StaffPerformanceController(AppDbContext db, CurrentUserService currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    [HttpGet]
    public async Task<ActionResult<StaffPerformanceReportDto>> Get([FromQuery] int days, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        if (actor.Role == UserRole.Employee)
        {
            throw new AppException(403, "Hiệu suất nhân viên chỉ dành cho quản lý/kế toán.", "forbidden");
        }

        var since = DateTimeOffset.UtcNow.AddDays(-Math.Clamp(days == 0 ? 30 : days, 1, 365));
        var users = await _db.Users.AsNoTracking().VisibleUsers(actor)
            .Where(u => u.IsActive)
            .ToListAsync(cancellationToken);
        var userIds = users.Select(u => u.Id).ToList();

        // Đơn được gán trong kỳ
        var orders = await _db.EbayOrders.AsNoTracking()
            .Where(o => o.AssigneeUserId != null && userIds.Contains(o.AssigneeUserId.Value) && o.OrderDate >= since)
            .Select(o => new { o.AssigneeUserId, o.PipelineStatus })
            .ToListAsync(cancellationToken);

        // Thời gian xử lý: audit chuyển sang SentToSupplier
        var pipelineAudits = await _db.AuditLogs.AsNoTracking()
            .Where(a => a.Action == "order.pipeline" && a.CreatedAt >= since && a.ActorUserId != null && userIds.Contains(a.ActorUserId.Value))
            .Select(a => new { a.ActorUserId, a.EntityId, a.MetadataJson, a.CreatedAt })
            .ToListAsync(cancellationToken);
        var sentAudits = pipelineAudits
            .Where(a => a.MetadataJson != null && a.MetadataJson.Contains("\"to\":\"SentToSupplier\""))
            .ToList();
        var auditOrderIds = sentAudits
            .Select(a => Guid.TryParse(a.EntityId, out var orderId) ? orderId : Guid.Empty)
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToList();
        var orderDates = await _db.EbayOrders.AsNoTracking()
            .Where(o => auditOrderIds.Contains(o.Id))
            .ToDictionaryAsync(o => o.Id, o => o.OrderDate, cancellationToken);

        // Chat: tin trả lời của user trong kỳ + tin khách ngay trước đó
        var outbound = await _db.InboxMessages.AsNoTracking()
            .Where(m => m.Direction == "Outbound" && m.SentAt >= since && m.SenderUserId != null && userIds.Contains(m.SenderUserId.Value))
            .Select(m => new { m.SenderUserId, m.ConversationId, m.SentAt })
            .ToListAsync(cancellationToken);
        var conversationIds = outbound.Select(m => m.ConversationId).Distinct().ToList();
        var inbound = await _db.InboxMessages.AsNoTracking()
            .Where(m => m.Direction == "Inbound" && conversationIds.Contains(m.ConversationId))
            .Select(m => new { m.ConversationId, m.SentAt })
            .ToListAsync(cancellationToken);
        var inboundByConversation = inbound.GroupBy(m => m.ConversationId)
            .ToDictionary(g => g.Key, g => g.Select(m => m.SentAt).OrderBy(t => t).ToList());

        // Doanh thu shop được gán
        var assignments = await _db.EbayAccountAssignments.AsNoTracking()
            .Where(a => userIds.Contains(a.UserId))
            .Select(a => new { a.UserId, a.EbayAccountId })
            .ToListAsync(cancellationToken);
        var accountIds = assignments.Select(a => a.EbayAccountId).Distinct().ToList();
        var revenueByAccount = await _db.EbayOrders.AsNoTracking()
            .Where(o => accountIds.Contains(o.EbayAccountId) && o.OrderDate >= since)
            .GroupBy(o => o.EbayAccountId)
            .Select(g => new { AccountId = g.Key, Revenue = g.Sum(o => o.Total) })
            .ToDictionaryAsync(g => g.AccountId, g => g.Revenue, cancellationToken);

        // Ghi công theo người làm listing: mọi đơn trong kỳ của các shop người xem thấy.
        // Báo cáo chỉ cho quản lý / kế toán / quản trị → phạm vi cả team (quản trị hệ thống: mọi team).
        var accountQuery = _db.EbayAccounts.AsNoTracking().AsQueryable();
        if (actor.Role != UserRole.SystemAdmin)
        {
            accountQuery = actor.TeamId is null ? accountQuery.Where(_ => false) : accountQuery.Where(a => a.TeamId == actor.TeamId);
        }

        var visibleAccountIds = await accountQuery.Select(a => a.Id).ToListAsync(cancellationToken);
        var periodOrders = await _db.EbayOrders.AsNoTracking()
            .Include(o => o.Lines)
            .Where(o => visibleAccountIds.Contains(o.EbayAccountId) && o.OrderDate >= since)
            .ToListAsync(cancellationToken);
        var creators = await ListingAttribution.BuildAsync(_db, periodOrders, cancellationToken);
        var listingSales = periodOrders
            .Where(o => creators.GetValueOrDefault(o.Id) is not null)
            .GroupBy(o => creators[o.Id]!.Value)
            .ToDictionary(g => g.Key, g => (Orders: g.Count(), Revenue: g.Sum(o => o.Total)));
        var unattributed = periodOrders.Where(o => creators.GetValueOrDefault(o.Id) is null).ToList();
        var listingsCreated = await _db.Listings.AsNoTracking()
            .Where(l => visibleAccountIds.Contains(l.EbayAccountId) && l.CreatedAt >= since && userIds.Contains(l.CreatedByUserId))
            .GroupBy(l => l.CreatedByUserId)
            .Select(g => new { UserId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.UserId, g => g.Count, cancellationToken);

        var result = users.Select(user =>
        {
            var myOrders = orders.Where(o => o.AssigneeUserId == user.Id).ToList();
            var myAudits = sentAudits.Where(a => a.ActorUserId == user.Id).ToList();
            var processDurations = myAudits
                .Select(a => Guid.TryParse(a.EntityId, out var orderId) && orderDates.TryGetValue(orderId, out var placedAt)
                    ? (double?)(a.CreatedAt - placedAt).TotalHours
                    : null)
                .Where(h => h is > 0)
                .Select(h => h!.Value)
                .ToList();
            var myOutbound = outbound.Where(m => m.SenderUserId == user.Id).ToList();
            var replyDurations = myOutbound
                .Select(m =>
                {
                    if (!inboundByConversation.TryGetValue(m.ConversationId, out var inbounds)) return (double?)null;
                    var previous = inbounds.LastOrDefault(t => t < m.SentAt);
                    return previous == default ? null : (double?)(m.SentAt - previous).TotalHours;
                })
                .Where(h => h is >= 0)
                .Select(h => h!.Value)
                .ToList();
            var myAccounts = assignments.Where(a => a.UserId == user.Id).Select(a => a.EbayAccountId).ToList();

            return new StaffPerformanceDto
            {
                UserId = user.Id,
                Name = user.DisplayName,
                Role = user.Role.ToString(),
                OrdersAssigned = myOrders.Count,
                OrdersShipped = myOrders.Count(o => o.PipelineStatus is OrderPipelineStatus.Shipped or OrderPipelineStatus.Completed),
                AvgProcessHours = processDurations.Count > 0 ? Math.Round(processDurations.Average(), 1) : null,
                ChatsReplied = myOutbound.Count,
                AvgReplyHours = replyDurations.Count > 0 ? Math.Round(replyDurations.Average(), 1) : null,
                RevenueManaged = myAccounts.Sum(id => revenueByAccount.TryGetValue(id, out var revenue) ? revenue : 0m),
                ListingsCreated = listingsCreated.GetValueOrDefault(user.Id),
                ListingOrders = listingSales.TryGetValue(user.Id, out var sales) ? sales.Orders : 0,
                ListingRevenue = listingSales.TryGetValue(user.Id, out var salesRevenue) ? salesRevenue.Revenue : 0m
            };
        })
        .OrderByDescending(row => row.ListingRevenue)
        .ThenByDescending(row => row.RevenueManaged)
        .ThenByDescending(row => row.OrdersAssigned)
        .ToList();

        return Ok(new StaffPerformanceReportDto
        {
            Rows = result,
            Orders = periodOrders.Count,
            UnattributedOrders = unattributed.Count,
            UnattributedRevenue = unattributed.Sum(o => o.Total)
        });
    }
}

using EbayManager.Api.Common.Errors;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.AlertRules;

public record InAppAlertDto(
    Guid Id,
    string EventKey,
    string EventLabel,
    string Title,
    string Message,
    string? Href,
    DateTimeOffset At,
    bool IsRead,
    DateTimeOffset? ReadAt);

public record InAppAlertListDto(IReadOnlyList<InAppAlertDto> Items, int UnreadCount);

public class InAppAlertService
{
    private readonly AppDbContext _db;

    public InAppAlertService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<InAppAlertListDto> ListAsync(
        User actor,
        bool unreadOnly,
        int take,
        CancellationToken cancellationToken)
    {
        var visible = Visible(actor);
        var readQuery = _db.AlertReadReceipts.AsNoTracking().Where(receipt => receipt.UserId == actor.Id);
        var unreadCount = await visible.CountAsync(
            alert => !readQuery.Any(receipt => receipt.AlertDeliveryId == alert.Id),
            cancellationToken);

        if (unreadOnly)
        {
            visible = visible.Where(alert => !readQuery.Any(receipt => receipt.AlertDeliveryId == alert.Id));
        }

        var rows = await visible
            .OrderByDescending(alert => alert.DetectedAt)
            .Take(Math.Clamp(take, 1, 100))
            .Select(alert => new
            {
                Alert = alert,
                ReadAt = readQuery
                    .Where(receipt => receipt.AlertDeliveryId == alert.Id)
                    .Select(receipt => (DateTimeOffset?)receipt.ReadAt)
                    .FirstOrDefault()
            })
            .ToListAsync(cancellationToken);

        return new InAppAlertListDto(
            rows.Select(row => new InAppAlertDto(
                row.Alert.Id,
                row.Alert.EventKey,
                AlertRuleCatalog.FindEvent(row.Alert.EventKey)?.Label ?? row.Alert.EventKey,
                row.Alert.Title,
                row.Alert.Message,
                row.Alert.TargetUrl,
                row.Alert.DetectedAt,
                row.ReadAt is not null,
                row.ReadAt)).ToList(),
            unreadCount);
    }

    public async Task MarkReadAsync(User actor, Guid alertId, CancellationToken cancellationToken)
    {
        if (!await Visible(actor).AnyAsync(alert => alert.Id == alertId, cancellationToken))
        {
            throw new AppException(404, "Không tìm thấy thông báo.", "not_found");
        }

        if (await _db.AlertReadReceipts.AnyAsync(
                receipt => receipt.AlertDeliveryId == alertId && receipt.UserId == actor.Id,
                cancellationToken))
        {
            return;
        }

        _db.AlertReadReceipts.Add(new AlertReadReceipt
        {
            Id = Guid.NewGuid(),
            AlertDeliveryId = alertId,
            UserId = actor.Id,
            ReadAt = DateTimeOffset.UtcNow
        });
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<int> MarkAllReadAsync(User actor, CancellationToken cancellationToken)
    {
        var userId = actor.Id;
        var ids = await Visible(actor)
            .Where(alert => !_db.AlertReadReceipts.Any(receipt =>
                receipt.AlertDeliveryId == alert.Id && receipt.UserId == userId))
            .Select(alert => alert.Id)
            .ToListAsync(cancellationToken);
        if (ids.Count == 0)
        {
            return 0;
        }

        var now = DateTimeOffset.UtcNow;
        _db.AlertReadReceipts.AddRange(ids.Select(alertId => new AlertReadReceipt
        {
            Id = Guid.NewGuid(),
            AlertDeliveryId = alertId,
            UserId = userId,
            ReadAt = now
        }));
        await _db.SaveChangesAsync(cancellationToken);
        return ids.Count;
    }

    private IQueryable<AlertDelivery> Visible(User actor)
    {
        var query = _db.AlertDeliveries.AsNoTracking().Where(alert => alert.Channel == AlertChannel.InApp);
        if (actor.Role == UserRole.SystemAdmin)
        {
            return query;
        }

        if (actor.TeamId is not Guid teamId)
        {
            return query.Where(_ => false);
        }

        query = query.Where(alert => alert.TeamId == teamId);
        if (actor.Role is UserRole.TeamAdmin or UserRole.Accountant)
        {
            return query;
        }

        var accountIds = _db.EbayAccounts.Where(account => account.TeamId == teamId &&
            account.Assignments.Any(a => a.UserId == actor.Id) && !account.Assignments.Any(a => a.UserId != actor.Id))
            .Select(account => account.Id);
        var orderIds = _db.EbayOrders
            .Where(order => accountIds.Contains(order.EbayAccountId))
            .Select(order => order.Id);
        var conversationIds = _db.Conversations
            .Where(conversation => accountIds.Contains(conversation.EbayAccountId))
            .Select(conversation => conversation.Id);

        return query.Where(alert => alert.LinkedEntityId != null && (
            (alert.LinkedEntityType == nameof(EbayAccount) && accountIds.Contains(alert.LinkedEntityId.Value))
            || (alert.LinkedEntityType == nameof(EbayOrder) && orderIds.Contains(alert.LinkedEntityId.Value))
            || (alert.LinkedEntityType == nameof(Conversation) && conversationIds.Contains(alert.LinkedEntityId.Value))));
    }
}

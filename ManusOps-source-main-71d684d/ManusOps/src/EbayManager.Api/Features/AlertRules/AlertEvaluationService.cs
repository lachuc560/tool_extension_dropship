using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Hubs;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.AlertRules;

public record AlertEvaluationResultDto(
    int RulesEvaluated,
    int SignalsMatched,
    int DeliveriesCreated,
    int UnsupportedRules,
    DateTimeOffset EvaluatedAt);

public record AlertDeliveryDto(
    Guid Id,
    Guid TeamId,
    Guid AlertRuleId,
    string EventKey,
    string EventLabel,
    string Channel,
    string ChannelLabel,
    string Title,
    string Message,
    string? TargetUrl,
    string Status,
    string StatusLabel,
    string? FailureReason,
    int AttemptCount,
    DateTimeOffset DetectedAt,
    DateTimeOffset? SentAt);

internal sealed record AlertSignal(
    string DedupeKey,
    string StoreName,
    string? TargetUrl,
    string? LinkedEntityType,
    Guid? LinkedEntityId,
    IReadOnlyDictionary<string, string> Variables);

public class AlertEvaluationService
{
    private readonly AppDbContext _db;
    private readonly IRealtimeNotifier _realtime;

    public AlertEvaluationService(AppDbContext db, IRealtimeNotifier realtime)
    {
        _db = db;
        _realtime = realtime;
    }

    public async Task<AlertEvaluationResultDto> EvaluateAsync(Guid? teamId, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var query = _db.AlertRules.AsNoTracking().Where(rule => rule.IsActive);
        if (teamId is Guid requestedTeamId)
        {
            query = query.Where(rule => rule.TeamId == requestedTeamId);
        }

        var rules = await query.OrderBy(rule => rule.TeamId).ThenBy(rule => rule.EventKey).ToListAsync(cancellationToken);
        var matched = 0;
        var created = 0;
        var unsupported = 0;
        var affectedTeams = new HashSet<Guid>();

        foreach (var rule in rules)
        {
            if (!AlertRuleCatalog.IsEngineSupported(rule.EventKey))
            {
                unsupported++;
                continue;
            }

            var signals = (await FindSignalsAsync(rule, now, cancellationToken))
                .DistinctBy(signal => signal.DedupeKey)
                .Take(200)
                .ToList();
            matched += signals.Count;
            if (signals.Count == 0)
            {
                continue;
            }

            var keys = signals.Select(signal => signal.DedupeKey).ToList();
            var existingKeys = await _db.AlertDeliveries.AsNoTracking()
                .Where(item => item.AlertRuleId == rule.Id && keys.Contains(item.DedupeKey))
                .Select(item => item.DedupeKey)
                .ToHashSetAsync(cancellationToken);
            var alertEvent = AlertRuleCatalog.FindEvent(rule.EventKey);

            foreach (var signal in signals.Where(signal => !existingKeys.Contains(signal.DedupeKey)))
            {
                var variables = new Dictionary<string, string>(signal.Variables, StringComparer.OrdinalIgnoreCase)
                {
                    ["shop_name"] = signal.StoreName,
                    ["url"] = signal.TargetUrl ?? string.Empty,
                    ["threshold_hours"] = rule.ThresholdHours?.ToString() ?? string.Empty,
                    ["threshold_count"] = rule.ThresholdCount?.ToString() ?? string.Empty
                };
                _db.AlertDeliveries.Add(new AlertDelivery
                {
                    Id = Guid.NewGuid(),
                    TeamId = rule.TeamId,
                    AlertRuleId = rule.Id,
                    EventKey = rule.EventKey,
                    Channel = rule.Channel,
                    DedupeKey = signal.DedupeKey,
                    Title = $"{alertEvent?.Label ?? rule.EventKey} · {signal.StoreName}",
                    Message = Render(rule.Template, variables),
                    TargetUrl = signal.TargetUrl,
                    LinkedEntityType = signal.LinkedEntityType,
                    LinkedEntityId = signal.LinkedEntityId,
                    Status = AlertDeliveryStatus.Detected,
                    DetectedAt = now,
                    UpdatedAt = now
                });
                affectedTeams.Add(rule.TeamId);
                created++;
            }
        }

        if (created > 0)
        {
            await _db.SaveChangesAsync(cancellationToken);
            foreach (var affectedTeamId in affectedTeams)
            {
                await _realtime.AlertUpdated(affectedTeamId, new { createdAt = now }, cancellationToken);
            }
        }

        return new AlertEvaluationResultDto(rules.Count, matched, created, unsupported, now);
    }

    public async Task<IReadOnlyList<AlertDeliveryDto>> ListAsync(
        User actor,
        Guid? teamId,
        int take,
        CancellationToken cancellationToken)
    {
        var query = _db.AlertDeliveries.AsNoTracking().AsQueryable();
        if (actor.Role != UserRole.SystemAdmin)
        {
            query = actor.TeamId is Guid actorTeamId
                ? query.Where(item => item.TeamId == actorTeamId)
                : query.Where(_ => false);
        }

        if (teamId is Guid requestedTeamId)
        {
            EnsureTeamAccess(actor, requestedTeamId);
            query = query.Where(item => item.TeamId == requestedTeamId);
        }

        var rows = await query
            .OrderByDescending(item => item.DetectedAt)
            .Take(Math.Clamp(take, 1, 200))
            .ToListAsync(cancellationToken);
        return rows.Select(ToDto).ToList();
    }

    public static void EnsureTeamAccess(User actor, Guid teamId)
    {
        if (!AccessRules.CanAccessTeam(actor, teamId))
        {
            throw new AppException(403, "Bạn không có quyền quét cảnh báo của team này.", "forbidden");
        }
    }

    private async Task<IReadOnlyList<AlertSignal>> FindSignalsAsync(
        AlertRule rule,
        DateTimeOffset now,
        CancellationToken cancellationToken) => rule.EventKey switch
    {
        "order.overdue" => await FindOverdueOrdersAsync(rule, now, cancellationToken),
        "shop.disconnected" => await FindDisconnectedShopsAsync(rule, cancellationToken),
        "shop.sync_failed" => await FindSyncFailuresAsync(rule, cancellationToken),
        "token.expiring" => await FindExpiringTokensAsync(rule, now, cancellationToken),
        "listing.push_failed" => await FindFailedListingBatchesAsync(rule, now, cancellationToken),
        "chat.sla_breach" => await FindChatSlaBreachesAsync(rule, now, cancellationToken),
        _ => []
    };

    private async Task<IReadOnlyList<AlertSignal>> FindOverdueOrdersAsync(
        AlertRule rule,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var cutoff = now.AddHours(-(rule.ThresholdHours ?? 24));
        var orders = await _db.EbayOrders.AsNoTracking()
            .Include(order => order.EbayAccount)
            .Where(order => order.TeamId == rule.TeamId
                && order.PipelineStatus == OrderPipelineStatus.Unprocessed
                && order.OrderDate <= cutoff)
            .OrderBy(order => order.OrderDate)
            .Take(200)
            .ToListAsync(cancellationToken);
        return orders.Select(order => new AlertSignal(
            $"order:{order.Id}:unprocessed",
            AccountName(order.EbayAccount),
            $"/orders/{order.Id}",
            nameof(EbayOrder),
            order.Id,
            new Dictionary<string, string> { ["order_id"] = order.EbayOrderId })).ToList();
    }

    private async Task<IReadOnlyList<AlertSignal>> FindDisconnectedShopsAsync(
        AlertRule rule,
        CancellationToken cancellationToken)
    {
        var accounts = await _db.EbayAccounts.AsNoTracking()
            .Where(account => account.TeamId == rule.TeamId && account.Status != EbayAccountStatus.Active)
            .OrderBy(account => account.StoreName)
            .Take(200)
            .ToListAsync(cancellationToken);
        return accounts.Select(account => new AlertSignal(
            $"shop:{account.Id}:status:{account.Status}",
            AccountName(account),
            $"/ebay-accounts?shopId={account.Id}",
            nameof(EbayAccount),
            account.Id,
            new Dictionary<string, string>())).ToList();
    }

    private async Task<IReadOnlyList<AlertSignal>> FindExpiringTokensAsync(
        AlertRule rule,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var cutoff = now.AddHours(rule.ThresholdHours ?? 168);
        var accounts = await _db.EbayAccounts.AsNoTracking()
            .Where(account => account.TeamId == rule.TeamId
                && account.RefreshTokenExpiresAt != null
                && account.RefreshTokenExpiresAt <= cutoff)
            .OrderBy(account => account.RefreshTokenExpiresAt)
            .Take(200)
            .ToListAsync(cancellationToken);
        return accounts.Select(account => new AlertSignal(
            $"shop:{account.Id}:refresh:{account.RefreshTokenExpiresAt:O}",
            AccountName(account),
            $"/ebay-accounts?shopId={account.Id}",
            nameof(EbayAccount),
            account.Id,
            new Dictionary<string, string>
            {
                ["expires_at"] = account.RefreshTokenExpiresAt?.ToString("O") ?? string.Empty
            })).ToList();
    }

    private async Task<IReadOnlyList<AlertSignal>> FindSyncFailuresAsync(
        AlertRule rule,
        CancellationToken cancellationToken)
    {
        var threshold = rule.ThresholdCount ?? 3;
        var failures = await (
            from checkpoint in _db.SyncCheckpoints.AsNoTracking()
            join account in _db.EbayAccounts.AsNoTracking() on checkpoint.EbayAccountId equals account.Id
            where account.TeamId == rule.TeamId
                && checkpoint.ConsecutiveFailures >= threshold
                && checkpoint.FailureSequenceStartedAt != null
            orderby checkpoint.LastFailedAt descending
            select new { checkpoint, account })
            .Take(200)
            .ToListAsync(cancellationToken);

        return failures.Select(row => new AlertSignal(
            $"shop:{row.account.Id}:sync:{row.checkpoint.JobName}:{row.checkpoint.FailureSequenceStartedAt:O}",
            AccountName(row.account),
            $"/account-health?shopId={row.account.Id}",
            nameof(EbayAccount),
            row.account.Id,
            new Dictionary<string, string>
            {
                ["sync_job"] = row.checkpoint.JobName,
                ["failure_count"] = row.checkpoint.ConsecutiveFailures.ToString()
            })).ToList();
    }

    private async Task<IReadOnlyList<AlertSignal>> FindFailedListingBatchesAsync(
        AlertRule rule,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var since = now.AddHours(-24);
        var failed = await _db.Listings.AsNoTracking()
            .Include(listing => listing.EbayAccount)
            .Where(listing => listing.TeamId == rule.TeamId
                && listing.Status == ListingStatus.Failed
                && listing.UpdatedAt >= since)
            .ToListAsync(cancellationToken);
        var threshold = rule.ThresholdCount ?? 10;
        return failed
            .GroupBy(listing => listing.EbayAccountId)
            .Where(group => group.Count() >= threshold)
            .Select(group =>
            {
                var account = group.First().EbayAccount;
                var channel = group.First().Channel == CatalogChannel.Pod ? "pod" : "dropship";
                return new AlertSignal(
                    $"shop:{group.Key}:listing-failed:{now:yyyy-MM-dd}",
                    AccountName(account),
                    $"/{channel}/listings?status=Failed&shopId={group.Key}",
                    nameof(EbayAccount),
                    group.Key,
                    new Dictionary<string, string> { ["threshold_count"] = group.Count().ToString() });
            })
            .Take(200)
            .ToList();
    }

    private async Task<IReadOnlyList<AlertSignal>> FindChatSlaBreachesAsync(
        AlertRule rule,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var cutoff = now.AddHours(-(rule.ThresholdHours ?? 2));
        var conversations = await _db.Conversations.AsNoTracking()
            .Include(conversation => conversation.EbayAccount)
            .Where(conversation => conversation.TeamId == rule.TeamId
                && conversation.Kind == ConversationKind.Member
                && conversation.State == ConversationState.Open
                && conversation.LastInboundAt != null
                && conversation.LastInboundAt <= cutoff
                && (conversation.LastOutboundAt == null || conversation.LastOutboundAt < conversation.LastInboundAt))
            .OrderBy(conversation => conversation.LastInboundAt)
            .Take(200)
            .ToListAsync(cancellationToken);
        return conversations.Select(conversation => new AlertSignal(
            $"conversation:{conversation.Id}:inbound:{conversation.LastInboundAt:O}",
            AccountName(conversation.EbayAccount),
            $"/inbox?conversationId={conversation.Id}",
            nameof(Conversation),
            conversation.Id,
            new Dictionary<string, string> { ["buyer_name"] = conversation.BuyerUsername })).ToList();
    }

    private static string Render(string template, IReadOnlyDictionary<string, string> variables)
    {
        var output = template;
        foreach (var (key, value) in variables)
        {
            output = output.Replace($"{{{{{key}}}}}", value, StringComparison.OrdinalIgnoreCase);
        }

        return output;
    }

    private static string AccountName(EbayAccount account) =>
        account.DisplayName ?? account.StoreName ?? account.Username ?? account.EbayUserId;

    private static AlertDeliveryDto ToDto(AlertDelivery delivery)
    {
        var alertEvent = AlertRuleCatalog.FindEvent(delivery.EventKey);
        return new AlertDeliveryDto(
            delivery.Id,
            delivery.TeamId,
            delivery.AlertRuleId,
            delivery.EventKey,
            alertEvent?.Label ?? delivery.EventKey,
            delivery.Channel.ToString(),
            AlertRuleCatalog.ChannelLabel(delivery.Channel),
            delivery.Title,
            delivery.Message,
            delivery.TargetUrl,
            delivery.Status.ToString(),
            delivery.Status switch
            {
                AlertDeliveryStatus.Detected => "Mới trên website",
                AlertDeliveryStatus.Sent => "Đã hiển thị",
                AlertDeliveryStatus.Failed => "Gửi thất bại",
                _ => delivery.Status.ToString()
            },
            delivery.FailureReason,
            delivery.AttemptCount,
            delivery.DetectedAt,
            delivery.SentAt);
    }
}

using EbayManager.Api.BackgroundJobs;
using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Common.Text;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.EbayAccounts;
using EbayManager.Api.Hubs;
using EbayManager.Api.Integrations.Ai;
using EbayManager.Api.Integrations.Ebay;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Inbox;

public class ConversationDto
{
    public Guid Id { get; set; }
    public Guid TeamId { get; set; }
    public Guid EbayAccountId { get; set; }
    public string? StoreName { get; set; }
    public string BuyerUsername { get; set; } = string.Empty;
    public string? ItemId { get; set; }
    public string Kind { get; set; } = nameof(ConversationKind.Member);
    public bool Unread { get; set; }
    public DateTimeOffset LastMessageAt { get; set; }
    public string State { get; set; } = nameof(ConversationState.Open);
    public Guid? AssigneeUserId { get; set; }
    public string? AssigneeName { get; set; }
    public DateTimeOffset? LastInboundAt { get; set; }
    /// <summary>Tin cuối là của khách và chưa được trả lời (State != Done).</summary>
    public bool AwaitingReply { get; set; }
    /// <summary>Hạn phản hồi = LastInboundAt + 12h khi AwaitingReply.</summary>
    public DateTimeOffset? ReplyDueAt { get; set; }
    /// <summary>Nội dung tin cuối (đã bóc HTML, cắt ngắn) cho danh sách hội thoại.</summary>
    public string? LastMessagePreview { get; set; }
    /// <summary>Tin cuối có ít nhất một tệp http/https hợp lệ.</summary>
    public bool LastMessageHasMedia { get; set; }
    /// <summary>Thư hệ thống eBay: dòng tiêu đề của thư mới nhất — giao diện dùng làm tiêu đề mục thay cho tên cửa hàng.</summary>
    public string? Subject { get; set; }
    /// <summary>Tin cuối do ai gửi: Inbound (khách) / Outbound (cửa hàng) / Note — danh sách hiện mũi tên "đã trả lời" như eBay.</summary>
    public string? LastMessageDirection { get; set; }
    /// <summary>Sản phẩm gắn với hội thoại (khớp dòng đơn theo listing + người mua, hoặc đơn gần nhất của người mua).</summary>
    public string? ItemTitle { get; set; }
    public string? ItemImageUrl { get; set; }
    /// <summary>Đơn gắn với hội thoại — link "Order number" như eBay Messages.</summary>
    public Guid? OrderId { get; set; }
    public string? EbayOrderId { get; set; }
    /// <summary>Đơn gắn kèm có đúng listing của hội thoại. false = chỉ là đơn gần nhất của người mua (sản phẩm có thể khác) — giao diện ghi rõ.</summary>
    public bool OrderMatchesItem { get; set; }
    public List<InboxMessageDto> Messages { get; set; } = [];
}

public class InboxMessageDto
{
    public Guid Id { get; set; }
    public string Direction { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public DateTimeOffset SentAt { get; set; }
    public string? SenderName { get; set; }
    /// <summary>Tin gốc là email HTML hệ thống của eBay — UI hiển thị dạng card thu gọn.</summary>
    public bool IsSystemEmail { get; set; }
    public List<InboxMediaDto> Media { get; set; } = [];
}

public class InboxMediaDto
{
    public string Type { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public string? Name { get; set; }
}

public class ReplyMessageRequest
{
    public string Body { get; set; } = string.Empty;
}

public class AssignConversationRequest
{
    public Guid? AssigneeUserId { get; set; }
}

public class ConversationStateRequest
{
    public string State { get; set; } = string.Empty;
}

public class InternalNoteRequest
{
    public string Body { get; set; } = string.Empty;
}

public class InboxSyncRequest
{
    /// <summary>Chỉ đồng bộ một cửa hàng (tùy chọn) — bỏ trống = mọi store Active trong phạm vi.</summary>
    public Guid? EbayAccountId { get; set; }
}

public class MarkAllReadRequest
{
    /// <summary>Member (mặc định) hoặc Ebay — đánh dấu theo tab đang mở.</summary>
    public string? Kind { get; set; }
    /// <summary>Giới hạn theo một cửa hàng (tùy chọn).</summary>
    public Guid? EbayAccountId { get; set; }
}

public class InboxService
{
    private readonly ILogger<InboxService> _logger;
    public const string JobName = "inbox";

    private readonly AppDbContext _db;
    private readonly IEbaySellClient _ebay;
    private readonly EbayAccountService _accounts;
    private readonly IRealtimeNotifier _realtime;
    private readonly IAiTextClient _ai;

    public InboxService(AppDbContext db, IEbaySellClient ebay, EbayAccountService accounts, IRealtimeNotifier realtime, IAiTextClient ai,
        ILogger<InboxService> logger)
    {
        _db = db;
        _ebay = ebay;
        _accounts = accounts;
        _realtime = realtime;
        _ai = ai;
        _logger = logger;
    }

    /// <summary>AI soạn NHÁP trả lời — không gửi, không lưu. Người phải sửa/duyệt rồi mới bấm gửi (nguyên tắc Phase 8).</summary>
    public async Task<AiReplySuggestion> SuggestReplyAsync(User actor, Guid id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var conversation = await Visible(actor).Include(c => c.EbayAccount).Include(c => c.Messages)
            .AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (conversation is null)
        {
            throw new AppException(404, "Không tìm thấy hội thoại.", "not_found");
        }

        if (conversation.Kind == ConversationKind.Ebay)
        {
            throw new AppException(409, "Thư hệ thống từ eBay — không cần trả lời.", "ebay_system_message");
        }

        var recent = conversation.Messages.OrderByDescending(m => m.SentAt).Take(12).OrderBy(m => m.SentAt)
            .Select(m => new AiChatTurn { Direction = m.Direction, Body = HtmlText.ToPlainText(m.Body) })
            .ToList();
        var itemDto = new ConversationDto
        {
            TeamId = conversation.TeamId, EbayAccountId = conversation.EbayAccountId, Kind = nameof(ConversationKind.Member),
            BuyerUsername = conversation.BuyerUsername, ItemId = conversation.ItemId
        };
        await AttachOrderContextAsync([itemDto], cancellationToken);
        await ResolveItemFromEbayAsync(conversation.EbayAccount!, null, itemDto, cancellationToken);
        return await _ai.SuggestReplyAsync(new AiReplyContext
        {
            StoreName = conversation.EbayAccount?.StoreName ?? conversation.EbayAccount?.Username,
            BuyerUsername = conversation.BuyerUsername,
            ItemId = conversation.ItemId,
            ItemTitle = itemDto.ItemTitle,
            RecentMessages = recent
        }, cancellationToken);
    }

    public async Task<IReadOnlyList<ConversationDto>> ListAsync(User actor, CancellationToken cancellationToken)
    {
        var rows = await Visible(actor).Include(c => c.EbayAccount).Include(c => c.Assignee).AsNoTracking()
            .OrderByDescending(c => c.LastMessageAt).Take(200).ToListAsync(cancellationToken);
        var dtos = rows.Select(c => ToDto(c, includeMessages: false)).ToList();

        // Preview tin cuối cho danh sách (subquery MAX — dịch được cả Postgres lẫn InMemory)
        var conversationIds = rows.Select(c => c.Id).ToList();
        if (conversationIds.Count > 0)
        {
            var lastMessages = await _db.InboxMessages.AsNoTracking()
                .Where(m => conversationIds.Contains(m.ConversationId))
                .Where(m => m.SentAt == _db.InboxMessages
                    .Where(x => x.ConversationId == m.ConversationId)
                    .Max(x => x.SentAt))
                .ToListAsync(cancellationToken);
            var lastByConversation = new Dictionary<Guid, InboxMessage>();
            foreach (var message in lastMessages)
            {
                lastByConversation[message.ConversationId] = message;
            }

            foreach (var dto in dtos)
            {
                if (lastByConversation.TryGetValue(dto.Id, out var last))
                {
                    ApplyLastMessage(dto, last);
                }
            }
        }

        await AttachOrderContextAsync(dtos, cancellationToken);
        return dtos;
    }

    private sealed record ItemInfo(string? Title, string? ImageUrl);

    /// <summary>Tên + ảnh listing tra từ Browse theo ItemId — dùng chung mọi request (InboxService là scoped). Tìm thấy giữ 24 giờ, không thấy/lỗi giữ ngắn.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (DateTimeOffset Expires, ItemInfo? Info)> BrowseItemCache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gắn sản phẩm + đơn cho hội thoại khách như eBay Messages. Sản phẩm luôn theo listing của hội thoại (ItemId), tìm lần lượt:
    /// dòng đơn của chính người mua → listing của cửa hàng / dòng đơn khác cùng listing → cache Browse. Không lấy sản phẩm của
    /// một đơn khác làm "sản phẩm đang hỏi". Chỉ khi hội thoại không có ItemId mới dùng đơn gần nhất của người mua.
    /// </summary>
    private async Task AttachOrderContextAsync(List<ConversationDto> dtos, CancellationToken cancellationToken)
    {
        var members = dtos.Where(d => d.Kind == nameof(ConversationKind.Member)).ToList();
        if (members.Count == 0) return;
        var buyers = members.Where(d => !string.IsNullOrWhiteSpace(d.BuyerUsername)).Select(d => d.BuyerUsername).Distinct().ToList();

        var candidates = buyers.Count == 0 ? [] : await _db.EbayOrders.AsNoTracking()
            .Where(o => o.BuyerUsername != null && buyers.Contains(o.BuyerUsername))
            .OrderByDescending(o => o.OrderDate)
            .Select(o => new
            {
                o.Id, o.EbayAccountId, o.EbayOrderId, o.BuyerUsername, o.OrderDate,
                Lines = o.Lines.Select(l => new { l.ItemId, l.Title, l.ImageUrl }).ToList()
            })
            .ToListAsync(cancellationToken);

        var itemIds = members.Select(d => d.ItemId).Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id!).Distinct().ToList();
        var shopItems = itemIds.Count == 0
            ? new Dictionary<string, ItemInfo>()
            : await LoadShopItemsAsync(itemIds, members.Select(d => d.TeamId).Distinct().ToList(), cancellationToken);

        foreach (var dto in members)
        {
            var hasItem = !string.IsNullOrWhiteSpace(dto.ItemId);
            var mine = candidates.Where(o => o.EbayAccountId == dto.EbayAccountId
                && string.Equals(o.BuyerUsername, dto.BuyerUsername, StringComparison.OrdinalIgnoreCase)).ToList();

            var byItem = !hasItem ? null
                : mine.Select(o => new { Order = o, Line = o.Lines.FirstOrDefault(l => l.ItemId == dto.ItemId) })
                    .FirstOrDefault(x => x.Line is not null);
            var order = byItem?.Order ?? mine.FirstOrDefault();
            if (order is not null)
            {
                dto.OrderId = order.Id;
                dto.EbayOrderId = order.EbayOrderId;
            }
            dto.OrderMatchesItem = byItem is not null;

            string? title = byItem?.Line?.Title;
            string? image = byItem?.Line?.ImageUrl;
            if (hasItem)
            {
                if (shopItems.TryGetValue(dto.ItemId!, out var shop))
                {
                    title ??= shop.Title;
                    image ??= shop.ImageUrl;
                }
                if ((title is null || image is null) && BrowseItemCache.TryGetValue(dto.ItemId!, out var cached)
                    && cached.Expires > DateTimeOffset.UtcNow && cached.Info is not null)
                {
                    title ??= cached.Info.Title;
                    image ??= cached.Info.ImageUrl;
                }
            }
            else if (order is not null)
            {
                var line = order.Lines.FirstOrDefault();
                title = line?.Title;
                image = line?.ImageUrl;
            }

            dto.ItemTitle = title ?? dto.ItemTitle;
            dto.ItemImageUrl = image ?? dto.ItemImageUrl;
        }
    }

    /// <summary>Tên + ảnh theo listing trong dữ liệu của app: listing đã đăng (Listing → Product) và mọi dòng đơn cùng listing của team.</summary>
    private async Task<Dictionary<string, ItemInfo>> LoadShopItemsAsync(List<string> itemIds, List<Guid> teamIds, CancellationToken cancellationToken)
    {
        var listings = await _db.Listings.AsNoTracking()
            .Where(l => l.EbayListingId != null && itemIds.Contains(l.EbayListingId) && teamIds.Contains(l.TeamId))
            .OrderByDescending(l => l.UpdatedAt)
            .Select(l => new
            {
                Id = l.EbayListingId!,
                Title = l.Title ?? l.Product.Title,
                Image = l.Product.Images.OrderBy(i => i.SortOrder).Select(i => i.Url).FirstOrDefault()
            })
            .ToListAsync(cancellationToken);
        var lines = await _db.EbayOrderLines.AsNoTracking()
            .Where(l => l.ItemId != null && itemIds.Contains(l.ItemId) && teamIds.Contains(l.Order.TeamId))
            .OrderByDescending(l => l.Order.OrderDate)
            .Select(l => new { Id = l.ItemId!, l.Title, l.ImageUrl })
            .Take(2000)
            .ToListAsync(cancellationToken);

        var result = new Dictionary<string, ItemInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var id in itemIds)
        {
            var listing = listings.FirstOrDefault(l => string.Equals(l.Id, id, StringComparison.OrdinalIgnoreCase));
            var sold = lines.Where(l => string.Equals(l.Id, id, StringComparison.OrdinalIgnoreCase)).ToList();
            var title = !string.IsNullOrWhiteSpace(listing?.Title) ? listing!.Title : sold.Select(l => l.Title).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t));
            var image = sold.Select(l => l.ImageUrl).FirstOrDefault(u => !string.IsNullOrWhiteSpace(u)) ?? listing?.Image;
            if (title is not null || image is not null)
            {
                result[id] = new ItemInfo(title, image);
            }
        }

        return result;
    }

    /// <summary>
    /// Hội thoại chưa khớp được sản phẩm trong DB (người hỏi trước khi mua, listing chưa bán cái nào…): hỏi eBay Browse khi mở hội thoại,
    /// rồi lưu vào hội thoại để các lần sau và danh sách không phải hỏi lại. Lỗi eBay không được làm hỏng việc mở hội thoại.
    /// </summary>
    private async Task ResolveItemFromEbayAsync(EbayAccount account, Conversation? stored, ConversationDto dto, CancellationToken cancellationToken)
    {
        if (dto.ItemTitle is not null || string.IsNullOrWhiteSpace(dto.ItemId)) return;
        ItemInfo? info;
        try
        {
            var token = await _accounts.GetValidAccessTokenAsync(account, cancellationToken);
            info = await BrowseItemAsync(token, dto.ItemId, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Lấy token để tra tên listing {ItemId} lỗi — hội thoại vẫn mở, hiện mã listing.", dto.ItemId);
            return;
        }

        if (info?.Title is null) return;
        dto.ItemTitle = info.Title;
        dto.ItemImageUrl ??= info.ImageUrl;
        if (stored is not null && StoreItemInfo(stored, info))
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
    }

    /// <summary>Tra Browse có cache dùng chung (tìm thấy 24 giờ, không thấy 1 giờ, lỗi 5 phút). Không ném lỗi eBay.</summary>
    private async Task<ItemInfo?> BrowseItemAsync(string token, string itemId, CancellationToken cancellationToken)
    {
        if (BrowseItemCache.TryGetValue(itemId, out var cached) && cached.Expires > DateTimeOffset.UtcNow)
        {
            return cached.Info;
        }

        ItemInfo? info = null;
        var ttl = TimeSpan.FromHours(1);
        try
        {
            var remote = await _ebay.GetItemSummaryByLegacyIdAsync(token, itemId, cancellationToken);
            if (remote is not null)
            {
                info = new ItemInfo(remote.Title, remote.ImageUrl);
                ttl = TimeSpan.FromHours(24);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Tra tên listing {ItemId} qua Browse lỗi.", itemId);
            ttl = TimeSpan.FromMinutes(5);
        }

        BrowseItemCache[itemId] = (DateTimeOffset.UtcNow.Add(ttl), info);
        return info;
    }

    /// <returns>true khi có thay đổi cần lưu.</returns>
    private static bool StoreItemInfo(Conversation conversation, ItemInfo info)
    {
        var title = Truncate(info.Title, 300);
        var image = Truncate(info.ImageUrl, 1000);
        if (title is null && image is null) return false;
        var changed = false;
        if (title is not null && conversation.ItemTitle != title) { conversation.ItemTitle = title; changed = true; }
        if (image is not null && conversation.ItemImageUrl != image) { conversation.ItemImageUrl = image; changed = true; }
        return changed;
    }

    private static string? Truncate(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Length > max ? value[..max] : value;

    private const int ItemBackfillPerRun = 25;

    /// <summary>
    /// Điền dần tên + ảnh listing cho hội thoại khách chưa có (tối đa <see cref="ItemBackfillPerRun"/> mỗi lượt sync, mới nhất trước):
    /// dữ liệu trong app trước, rồi mới hỏi Browse. Sau vài lượt sync mọi hội thoại đều có tên ngay ở danh sách.
    /// </summary>
    private async Task BackfillItemInfoAsync(EbayAccount account, string token, CancellationToken cancellationToken)
    {
        var pending = await _db.Conversations
            .Where(c => c.EbayAccountId == account.Id && c.Kind == ConversationKind.Member && c.ItemId != null && c.ItemTitle == null)
            .OrderByDescending(c => c.LastMessageAt)
            .Take(ItemBackfillPerRun)
            .ToListAsync(cancellationToken);
        if (pending.Count == 0) return;

        var shopItems = await LoadShopItemsAsync(pending.Select(c => c.ItemId!).Distinct().ToList(), [account.TeamId], cancellationToken);
        foreach (var conversation in pending)
        {
            if (!shopItems.TryGetValue(conversation.ItemId!, out var info) || info.Title is null)
            {
                info = await BrowseItemAsync(token, conversation.ItemId!, cancellationToken);
            }
            if (info?.Title is not null)
            {
                StoreItemInfo(conversation, info);
            }
        }
    }

    /// <summary>Gắn preview tin cuối; tin cuối là EMAIL hệ thống của eBay thì không tính "chờ trả lời"/SLA — không ai chat với email.</summary>
    private static void ApplyLastMessage(ConversationDto dto, InboxMessage last)
    {
        var parsed = ParseMediaBody(last.Body);
        var preview = parsed.Body.Replace('\n', ' ');
        dto.LastMessagePreview = preview.Length > 140 ? preview[..140].TrimEnd() + '…' : preview;
        dto.LastMessageHasMedia = parsed.Media.Count > 0;
        dto.LastMessageDirection = last.Direction;
        if (string.Equals(dto.Kind, nameof(ConversationKind.Ebay), StringComparison.Ordinal))
        {
            dto.Subject = SubjectOf(parsed.Body);
        }
        if (last.Direction == "Inbound" && HtmlText.IsHtmlEmail(last.Body))
        {
            dto.AwaitingReply = false;
            dto.ReplyDueAt = null;
        }
    }

    public async Task<ConversationDto> GetAsync(User actor, Guid id, CancellationToken cancellationToken)
    {
        var conversation = await Visible(actor).Include(c => c.EbayAccount).Include(c => c.Assignee).Include(c => c.Messages)
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (conversation is null)
        {
            throw new AppException(404, "Không tìm thấy hội thoại.", "not_found");
        }

        // Chỉ người vận hành mới làm mất cờ "chưa đọc"; Kế toán xem không ảnh hưởng hàng đợi của nhân viên.
        if (conversation.Unread && actor.Role != UserRole.Accountant)
        {
            conversation.Unread = false;
            await _db.SaveChangesAsync(cancellationToken);
        }

        var senderNames = await SenderNamesAsync(conversation, cancellationToken);
        var dto = ToDto(conversation, includeMessages: true, senderNames);
        var last = conversation.Messages.OrderByDescending(m => m.SentAt).FirstOrDefault();
        if (last is not null)
        {
            ApplyLastMessage(dto, last);
        }
        await AttachOrderContextAsync([dto], cancellationToken);
        if (actor.Role != UserRole.Accountant)
            await ResolveItemFromEbayAsync(conversation.EbayAccount, conversation, dto, cancellationToken);

        return dto;
    }

    /// <summary>Đánh dấu đã đọc mọi hội thoại chưa đọc trong phạm vi user thấy được — mặc định chỉ tab Khách (Member).</summary>
    public async Task<int> MarkAllReadAsync(User actor, MarkAllReadRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var kind = Enum.TryParse<ConversationKind>(request.Kind, true, out var parsed) ? parsed : ConversationKind.Member;
        var query = Visible(actor).Where(c => c.Unread && c.Kind == kind);
        if (request.EbayAccountId is Guid accountId)
        {
            query = query.Where(c => c.EbayAccountId == accountId);
        }

        var rows = await query.ToListAsync(cancellationToken);
        foreach (var conversation in rows)
        {
            conversation.Unread = false;
        }

        await _db.SaveChangesAsync(cancellationToken);
        return rows.Count;
    }

    public async Task<ConversationDto> AssignAsync(User actor, Guid id, AssignConversationRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var conversation = await Visible(actor).Include(c => c.EbayAccount)
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (conversation is null)
        {
            throw new AppException(404, "Không tìm thấy hội thoại.", "not_found");
        }

        AccessRules.EnsureCanAssign(actor, request.AssigneeUserId);
        if (request.AssigneeUserId is Guid assigneeId)
        {
            var assignee = await _db.Users.FirstOrDefaultAsync(u => u.Id == assigneeId && u.IsActive, cancellationToken);
            if (assignee is null || (assignee.Role != UserRole.SystemAdmin && assignee.TeamId != conversation.TeamId))
            {
                throw new AppException(400, "Người phụ trách phải là thành viên đang hoạt động của team.", "validation_error",
                    new Dictionary<string, string[]> { ["assigneeUserId"] = ["Chọn user cùng team."] });
            }
        }

        var previous = conversation.AssigneeUserId;
        conversation.AssigneeUserId = request.AssigneeUserId;
        _db.AuditLogs.Add(Audit(actor.Id, "conversation.assign", conversation.Id, new { from = previous, to = request.AssigneeUserId }));
        await _db.SaveChangesAsync(cancellationToken);
        await _realtime.InboxUpdated(conversation.TeamId, new { conversation.Id }, cancellationToken);
        return await GetAsync(actor, id, cancellationToken);
    }

    public async Task<ConversationDto> SetStateAsync(User actor, Guid id, ConversationStateRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        if (!Enum.TryParse<ConversationState>(request.State, true, out var state))
        {
            throw new AppException(400, "Trạng thái không hợp lệ.", "validation_error",
                new Dictionary<string, string[]> { ["state"] = ["Dùng: Open, WaitingBuyer, Done."] });
        }

        var conversation = await Visible(actor).Include(c => c.EbayAccount)
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (conversation is null)
        {
            throw new AppException(404, "Không tìm thấy hội thoại.", "not_found");
        }

        var previous = conversation.State;
        conversation.State = state;
        _db.AuditLogs.Add(Audit(actor.Id, "conversation.state", conversation.Id, new { from = previous.ToString(), to = state.ToString() }));
        await _db.SaveChangesAsync(cancellationToken);
        await _realtime.InboxUpdated(conversation.TeamId, new { conversation.Id }, cancellationToken);
        return await GetAsync(actor, id, cancellationToken);
    }

    /// <summary>Ghi chú nội bộ — lưu vào thread, KHÔNG gửi eBay, không đổi mốc SLA.</summary>
    public async Task<ConversationDto> AddNoteAsync(User actor, Guid id, string body, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        if (string.IsNullOrWhiteSpace(body))
        {
            throw new AppException(400, "Nội dung ghi chú trống.", "validation_error",
                new Dictionary<string, string[]> { ["body"] = ["Nhập nội dung."] });
        }

        var conversation = await Visible(actor).Include(c => c.EbayAccount)
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (conversation is null)
        {
            throw new AppException(404, "Không tìm thấy hội thoại.", "not_found");
        }

        _db.InboxMessages.Add(new InboxMessage
        {
            Id = Guid.NewGuid(),
            ConversationId = conversation.Id,
            ExternalMessageId = $"note-{Guid.NewGuid():N}",
            Direction = "Note",
            Body = body.Trim(),
            SentAt = DateTimeOffset.UtcNow,
            SenderUserId = actor.Id
        });
        _db.AuditLogs.Add(Audit(actor.Id, "conversation.note", conversation.Id, null));
        await _db.SaveChangesAsync(cancellationToken);
        await _realtime.InboxUpdated(conversation.TeamId, new { conversation.Id }, cancellationToken);
        return await GetAsync(actor, id, cancellationToken);
    }

    public async Task<ConversationDto> ReplyAsync(User actor, Guid id, string body, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        if (string.IsNullOrWhiteSpace(body))
        {
            throw new AppException(400, "Nội dung trả lời trống.", "validation_error",
                new Dictionary<string, string[]> { ["body"] = ["Nhập nội dung."] });
        }

        var conversation = await Visible(actor).Include(c => c.EbayAccount).Include(c => c.Assignee).Include(c => c.Messages)
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (conversation is null)
        {
            throw new AppException(404, "Không tìm thấy hội thoại.", "not_found");
        }

        if (conversation.Kind == ConversationKind.Ebay)
        {
            throw new AppException(409, "Đây là thư hệ thống từ eBay — không trả lời được từ app.", "ebay_system_message");
        }

        if (string.IsNullOrWhiteSpace(conversation.ExternalConversationId))
        {
            throw new AppException(409, "Hội thoại chưa có conversationId eBay. Đồng bộ inbox rồi thử lại.", "missing_conversation_id");
        }

        var token = await _accounts.GetValidAccessTokenAsync(conversation.EbayAccount, cancellationToken);
        await _ebay.SendMessageAsync(token, conversation.ExternalConversationId, body.Trim(), cancellationToken);
        var sentToEbay = true;

        var outbound = new InboxMessage
        {
            Id = Guid.NewGuid(),
            ConversationId = conversation.Id,
            ExternalMessageId = $"local-{Guid.NewGuid():N}",
            Direction = "Outbound",
            Body = body.Trim(),
            SentAt = DateTimeOffset.UtcNow,
            SenderUserId = actor.Id
        };
        _db.InboxMessages.Add(outbound);
        conversation.LastMessageAt = outbound.SentAt;
        conversation.LastOutboundAt = outbound.SentAt;
        conversation.Unread = false;
        if (conversation.State == ConversationState.Open)
        {
            conversation.State = ConversationState.WaitingBuyer;
        }

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (sentToEbay)
        {
            // Tin đã tới eBay. Không được để người dùng gửi lại (buyer sẽ nhận 2 tin) — báo rõ và yêu cầu đồng bộ.
            _logger.LogError(ex, "Reply sent to eBay but could not be saved for conversation {Id}", conversation.Id);
            throw new AppException(502, "Tin đã gửi tới eBay nhưng chưa lưu được vào hệ thống. KHÔNG gửi lại; bấm Đồng bộ để tải lại hội thoại.", "reply_saved_failed");
        }

        await _realtime.InboxUpdated(conversation.TeamId, new { conversation.Id }, cancellationToken);
        var senderNames = await SenderNamesAsync(conversation, cancellationToken);
        return ToDto(conversation, includeMessages: true, senderNames);
    }

    public async Task SyncAccountAsync(EbayAccount account, CancellationToken cancellationToken)
    {
        var checkpoint = await _db.SyncCheckpoints
            .FirstOrDefaultAsync(c => c.EbayAccountId == account.Id && c.JobName == JobName, cancellationToken);
        var token = await _accounts.GetValidAccessTokenAsync(account, cancellationToken);
        var conversationsMarkedRead = new HashSet<Guid>();

        // Quét cả hai loại: tin nhắn khách (CSKH, có SLA) và thư hệ thống từ eBay (chỉ đọc)
        foreach (var (conversationType, kind) in new[]
                 {
                     ("FROM_MEMBERS", ConversationKind.Member),
                     ("FROM_EBAY", ConversationKind.Ebay)
                 })
        {
            string? offset = null;
            do
            {
                var page = await _ebay.GetConversationsAsync(token, conversationType, offset, 50, cancellationToken);
                foreach (var remote in page.Conversations)
                {
                    if (string.IsNullOrWhiteSpace(remote.ConversationId))
                    {
                        continue;
                    }

                    // Hội thoại không đổi kể từ lần đồng bộ trước (và đã có trong DB) thì không gọi thêm API tin nhắn —
                    // trước đây mỗi 5 phút gọi lại toàn bộ hội thoại của mọi store.
                    var skipMessageFetch = remote.Messages.Count == 0
                        && checkpoint?.CursorTime is DateTimeOffset since
                        && remote.LastModified != default
                        && remote.LastModified < since.AddMinutes(-30)
                        && await _db.Conversations.AnyAsync(c => c.EbayAccountId == account.Id && c.ExternalConversationId == remote.ConversationId, cancellationToken);

                    IReadOnlyList<RemoteMessage> messages = skipMessageFetch
                        ? []
                        : remote.Messages.Count > 0
                            ? remote.Messages
                            : await _ebay.GetConversationMessagesAsync(token, remote.ConversationId, remote.ConversationType ?? conversationType, cancellationToken);
                    // Không lọc theo ngày: tin nhắn đã nằm sẵn trong payload hội thoại, cắt bớt chỉ làm mất
                    // lịch sử CSKH (dedup theo ExternalMessageId nên chạy lại không tạo trùng)
                    foreach (var message in messages.Where(m => !string.IsNullOrWhiteSpace(m.MessageId)))
                    {
                        // eBay trả senderUsername/recipientUsername; tin do chính cửa hàng gửi trên eBay là Outbound,
                        // đối tác = bên còn lại. Không có sender (client giả/webhook cũ) thì giữ cách cũ: coi là tin khách.
                        var fromStore = !string.IsNullOrWhiteSpace(message.SenderUsername) && NamesMatch(account, message.SenderUsername);
                        var counterpart = fromStore
                            ? message.RecipientUsername ?? message.BuyerUsername
                            : message.SenderUsername ?? message.BuyerUsername;
                        var buyer = string.IsNullOrWhiteSpace(counterpart) && kind == ConversationKind.Ebay ? "eBay" : counterpart ?? string.Empty;
                        await IngestAsync(
                            account,
                            message.ConversationId,
                            message.MessageId,
                            buyer,
                            message.ItemId ?? remote.ItemId,
                            message.Body,
                            message.SentAt,
                            cancellationToken,
                            kind,
                            fromStore,
                            message.ReadOnEbay,
                            message.MediaUrls);
                    }

                    if (remote.UnreadCount == 0)
                    {
                        var storedConversation = _db.Conversations.Local.FirstOrDefault(c =>
                            c.EbayAccountId == account.Id && c.ExternalConversationId == remote.ConversationId);
                        storedConversation ??= await _db.Conversations.FirstOrDefaultAsync(c =>
                            c.EbayAccountId == account.Id && c.ExternalConversationId == remote.ConversationId, cancellationToken);
                        if (storedConversation?.Unread == true)
                        {
                            // Seller Hub là nguồn sự thật khi người vận hành đã đọc hết hội thoại ở eBay.
                            storedConversation.Unread = false;
                            conversationsMarkedRead.Add(storedConversation.Id);
                        }
                    }
                }

                offset = page.NextOffset;
            }
            while (!string.IsNullOrWhiteSpace(offset));
        }

        // Hội thoại vừa Add trong lượt này phải nằm trong DB trước khi truy vấn danh sách cần điền tên.
        await _db.SaveChangesAsync(cancellationToken);
        await BackfillItemInfoAsync(account, token, cancellationToken);

        if (checkpoint is null)
        {
            checkpoint = new SyncCheckpoint { Id = Guid.NewGuid(), EbayAccountId = account.Id, JobName = JobName };
            _db.SyncCheckpoints.Add(checkpoint);
        }

        var syncedAt = DateTimeOffset.UtcNow;
        checkpoint.CursorTime = syncedAt;
        SyncHealthTracker.MarkSuccess(checkpoint, syncedAt);
        await _db.SaveChangesAsync(cancellationToken);
        foreach (var conversationId in conversationsMarkedRead)
        {
            // Phát sau khi lưu để màn hình tải lại luôn thấy trạng thái đã đọc mới nhất.
            await _realtime.InboxUpdated(account.TeamId, new { Id = conversationId }, cancellationToken);
        }
    }

    public async Task<bool> IngestWebhookAsync(EbayInboxNotification notification, CancellationToken cancellationToken)
    {
        if (await _db.WebhookEvents.AnyAsync(e => e.EventId == notification.NotificationId, cancellationToken))
        {
            return false;
        }

        var account = await FindAccountAsync(notification.RecipientUserName, cancellationToken);
        // Không tìm được đúng một store nhận: ghi nhận là CHƯA xử lý và log, không trả "đã xử lý" giả.
        // Full rescan định kỳ sẽ lấy lại tin này qua API.
        _db.WebhookEvents.Add(new WebhookEvent
        {
            Id = Guid.NewGuid(),
            EventId = notification.NotificationId,
            Topic = notification.Topic,
            Processed = account is not null
        });
        if (account is null)
        {
            _logger.LogWarning("Inbox webhook {EventId} could not be matched to exactly one active store (recipient hash {RecipientHash})",
                notification.NotificationId,
                Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(notification.RecipientUserName ?? string.Empty)))[..12]);
        }

        if (account is not null)
        {
            await IngestAsync(
                account,
                notification.ConversationId,
                notification.MessageId,
                notification.SenderUserName,
                notification.ListingId,
                notification.MessageBody,
                notification.EventDate,
                cancellationToken);
        }

        await _db.SaveChangesAsync(cancellationToken);
        return true;
    }

    private async Task<EbayAccount?> FindAccountAsync(string recipient, CancellationToken cancellationToken)
    {
        var accounts = await _db.EbayAccounts
            .Where(a => a.Status == EbayAccountStatus.Active)
            .ToListAsync(cancellationToken);
        var matches = accounts.Where(a => NamesMatch(a, recipient)).ToList();
        return matches.Count == 1 ? matches[0] : null;
    }

    private static bool NamesMatch(EbayAccount account, string name) =>
        string.Equals(account.Username, name, StringComparison.OrdinalIgnoreCase)
        || string.Equals(account.EbayUserId, name, StringComparison.OrdinalIgnoreCase)
        || string.Equals(account.StoreName, name, StringComparison.OrdinalIgnoreCase);

    private static string NormalizeReplyBody(string body) =>
        string.Join(' ', WithoutMediaMarkerLines(body).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private async Task IngestAsync(
        EbayAccount account,
        string conversationId,
        string messageId,
        string buyer,
        string? itemId,
        string body,
        DateTimeOffset sentAt,
        CancellationToken cancellationToken,
        ConversationKind kind = ConversationKind.Member,
        bool fromStore = false,
        bool? readOnEbay = null,
        IReadOnlyList<(string Type, string Url, string? Name)>? mediaUrls = null)
    {
        // Tra Local trước: hội thoại mới Add trong cùng lượt sync chưa nằm trong DB,
        // query DB không thấy → Add lần hai → 23505 trùng unique index.
        var hasExternalId = !string.IsNullOrWhiteSpace(conversationId);
        var conversation = hasExternalId
            ? _db.Conversations.Local.FirstOrDefault(c => c.EbayAccountId == account.Id && c.ExternalConversationId == conversationId)
            : null;
        if (conversation is null && hasExternalId)
        {
            conversation = await _db.Conversations.Include(c => c.Messages)
                .FirstOrDefaultAsync(c => c.EbayAccountId == account.Id && c.ExternalConversationId == conversationId, cancellationToken);
            // Hội thoại cũ tạo trước S2 (chưa có conversationId) cùng người mua + item: nhận lại thay vì tạo thread thứ hai.
            conversation ??= await _db.Conversations.Include(c => c.Messages)
                .FirstOrDefaultAsync(c => c.EbayAccountId == account.Id && c.ExternalConversationId == null
                    && c.BuyerUsername == buyer && c.ItemId == itemId && c.Kind == kind, cancellationToken);
        }

        // Chỉ gộp theo (buyer, item) khi webhook không cho conversationId và là tin khách (Member).
        // Thư hệ thống eBay không gộp theo cách này — tránh dồn mọi email vào một hội thoại vô hạn,
        // và không gộp thread thứ hai của cùng buyer/item vào thread cũ (trả lời sẽ đi sai thread).
        if (conversation is null && !hasExternalId && kind == ConversationKind.Member)
        {
            conversation = _db.Conversations.Local
                .FirstOrDefault(c => c.EbayAccountId == account.Id && c.BuyerUsername == buyer && c.ItemId == itemId && c.Kind == ConversationKind.Member);
            conversation ??= await _db.Conversations.Include(c => c.Messages)
                .FirstOrDefaultAsync(c => c.EbayAccountId == account.Id && c.BuyerUsername == buyer && c.ItemId == itemId && c.Kind == ConversationKind.Member, cancellationToken);
        }
        if (conversation is null)
        {
            conversation = new Conversation
            {
                Id = Guid.NewGuid(),
                TeamId = account.TeamId,
                EbayAccountId = account.Id,
                ExternalConversationId = hasExternalId ? conversationId : null,
                BuyerUsername = buyer,
                ItemId = itemId,
                Kind = kind,
                Unread = false,
                // Entity mặc định LastMessageAt = UtcNow; với hội thoại cũ kéo lần đầu thì mốc phải là tin đầu tiên,
                // không phải giờ đồng bộ — nếu không danh sách sẽ xếp thread cũ lên đầu như thể vừa có tin.
                LastMessageAt = sentAt
            };
            _db.Conversations.Add(conversation);
        }
        else if (hasExternalId && string.IsNullOrWhiteSpace(conversation.ExternalConversationId))
        {
            conversation.ExternalConversationId = conversationId;
        }

        if (conversation.Messages.Any(m => m.ExternalMessageId == messageId))
        {
            return;
        }

        var storedBody = AppendMediaLines(body, mediaUrls);
        if (fromStore)
        {
            var normalizedBody = NormalizeReplyBody(storedBody);
            var localMessage = conversation.Messages
                .Where(m => m.Direction == "Outbound"
                    && m.ExternalMessageId.StartsWith("local-", StringComparison.Ordinal)
                    && Math.Abs((m.SentAt - sentAt).TotalMinutes) <= 10
                    && string.Equals(NormalizeReplyBody(m.Body), normalizedBody, StringComparison.OrdinalIgnoreCase))
                .OrderBy(m => Math.Abs((m.SentAt - sentAt).TotalMinutes))
                .FirstOrDefault();
            if (localMessage is not null)
            {
                // eBay cấp id thật sau khi đã nhận tin từ app; thay id trên bản local để không hiện hai bong bóng.
                localMessage.ExternalMessageId = messageId;
                localMessage.SentAt = sentAt;
                localMessage.Body = AppendMediaLines(localMessage.Body, mediaUrls);
                conversation.LastMessageAt = conversation.Messages.Max(m => m.SentAt);
                return;
            }
        }

        var stored = new InboxMessage
        {
            Id = Guid.NewGuid(),
            ConversationId = conversation.Id,
            ExternalMessageId = messageId,
            Direction = fromStore ? "Outbound" : "Inbound",
            Body = storedBody,
            SentAt = sentAt
        };
        // Add tường minh: add qua navigation của conversation đã tồn tại sẽ bị EF đánh Modified (key preset)
        _db.InboxMessages.Add(stored);
        conversation.Messages.Add(stored);
        // eBay trả tin mới nhất trước; gán thẳng sẽ để lại tin CŨ nhất → danh sách hiện "249 ngày trước"
        // cho hội thoại vừa có tin hôm nay. Luôn giữ mốc mới nhất.
        if (sentAt > conversation.LastMessageAt)
        {
            conversation.LastMessageAt = sentAt;
        }

        if (fromStore)
        {
            // Tin cửa hàng tự gửi trên eBay (không qua app): tính là đã trả lời, không đánh chưa đọc, không mở lại SLA.
            if (conversation.LastOutboundAt is null || sentAt > conversation.LastOutboundAt)
            {
                conversation.LastOutboundAt = sentAt;
            }
            if (conversation.Kind == ConversationKind.Member
                && conversation.State == ConversationState.Open
                && (conversation.LastInboundAt is null || conversation.LastOutboundAt > conversation.LastInboundAt))
            {
                conversation.State = ConversationState.WaitingBuyer;
            }
            await _realtime.InboxUpdated(account.TeamId, new { conversation.Id }, cancellationToken);
            return;
        }

        if (readOnEbay != true)
        {
            conversation.Unread = true;
        }
        if (conversation.LastInboundAt is null || sentAt > conversation.LastInboundAt)
        {
            conversation.LastInboundAt = sentAt;
        }

        // Khách nhắn mới → hội thoại cần xử lý lại, kể cả khi đã Done — nhưng chỉ khi tin đó mới hơn tin mình đã trả lời
        // (đồng bộ lần đầu kéo cả lịch sử cũ, không được mở lại hội thoại đã trả lời xong).
        // Thư hệ thống eBay không cần xử lý/SLA → luôn Done (chỉ đọc).
        if (conversation.Kind == ConversationKind.Ebay)
        {
            conversation.State = ConversationState.Done;
        }
        else if (conversation.LastOutboundAt is null || sentAt > conversation.LastOutboundAt)
        {
            conversation.State = ConversationState.Open;
        }
        await _realtime.InboxUpdated(account.TeamId, new { conversation.Id }, cancellationToken);
    }

    /// <summary>
    /// UI-12: nút "Đồng bộ" trên trang Chat — hành động chủ động của người dùng nên gọi eBay ngay
    /// (không chờ job 5 phút). Scope store theo vai trò như Visible(); Kế toán bị chặn (EnsureCanOperate).
    /// </summary>
    public async Task<int> SyncNowAsync(User actor, Guid? ebayAccountId, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var accounts = _db.EbayAccounts.Where(a => a.Status == EbayAccountStatus.Active);
        if (actor.Role != UserRole.SystemAdmin)
        {
            accounts = actor.Role == UserRole.TeamAdmin
                ? actor.TeamId is Guid teamId ? accounts.Where(a => a.TeamId == teamId) : accounts.Where(_ => false)
                : accounts.Where(a => a.Assignments.Any(x => x.UserId == actor.Id));
        }

        if (ebayAccountId is Guid accountId)
        {
            accounts = accounts.Where(a => a.Id == accountId);
        }

        var rows = await accounts.ToListAsync(cancellationToken);
        foreach (var account in rows)
        {
            await SyncAccountAsync(account, cancellationToken);
        }

        return rows.Count;
    }

    private IQueryable<Conversation> Visible(User actor)
    {
        var query = _db.Conversations.AsQueryable();
        if (actor.Role == UserRole.SystemAdmin) return query;
        if (actor.Role is UserRole.TeamAdmin or UserRole.Accountant)
        {
            return actor.TeamId is null ? query.Where(_ => false) : query.Where(c => c.TeamId == actor.TeamId);
        }

        return query.Where(c => c.EbayAccount.Assignments.Any(a => a.UserId == actor.Id));
    }

    private async Task<Dictionary<Guid, string>> SenderNamesAsync(Conversation conversation, CancellationToken cancellationToken)
    {
        var ids = conversation.Messages.Where(m => m.SenderUserId is not null).Select(m => m.SenderUserId!.Value).Distinct().ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        return await _db.Users.AsNoTracking().Where(u => ids.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);
    }

    /// <summary>SLA phản hồi mặc định 12 giờ kể từ tin cuối của khách.</summary>
    public const int ReplySlaHours = 12;

    /// <summary>Dòng đầu tiên không rỗng của thư (thư hệ thống eBay mở đầu bằng tiêu đề), cắt 120 ký tự.</summary>
    private static string? SubjectOf(string plainBody)
    {
        var line = plainBody.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0);
        if (string.IsNullOrEmpty(line)) return null;
        return line.Length > 120 ? line[..120].TrimEnd() + '…' : line;
    }

    private static ConversationDto ToDto(Conversation conversation, bool includeMessages, Dictionary<Guid, string>? senderNames = null)
    {
        var awaiting = conversation.State != ConversationState.Done
            && conversation.LastInboundAt is not null
            && (conversation.LastOutboundAt is null || conversation.LastOutboundAt < conversation.LastInboundAt);
        return new ConversationDto
        {
            Id = conversation.Id,
            TeamId = conversation.TeamId,
            EbayAccountId = conversation.EbayAccountId,
            StoreName = conversation.EbayAccount?.StoreName ?? conversation.EbayAccount?.Username,
            BuyerUsername = conversation.BuyerUsername,
            ItemId = conversation.ItemId,
            ItemTitle = conversation.ItemTitle,
            ItemImageUrl = conversation.ItemImageUrl,
            Kind = conversation.Kind.ToString(),
            Unread = conversation.Unread,
            LastMessageAt = conversation.LastMessageAt,
            State = conversation.State.ToString(),
            AssigneeUserId = conversation.AssigneeUserId,
            AssigneeName = conversation.Assignee?.DisplayName,
            LastInboundAt = conversation.LastInboundAt,
            AwaitingReply = awaiting,
            ReplyDueAt = awaiting ? conversation.LastInboundAt!.Value.AddHours(ReplySlaHours) : null,
            Subject = includeMessages && conversation.Kind == ConversationKind.Ebay && conversation.Messages.Count > 0
                ? SubjectOf(ParseMediaBody(conversation.Messages.OrderByDescending(m => m.SentAt).First().Body).Body)
                : null,
            Messages = includeMessages
                ? conversation.Messages.OrderBy(m => m.SentAt).Select(m => ToMessageDto(m, senderNames)).ToList()
                : []
        };
    }

    private static InboxMessageDto ToMessageDto(InboxMessage message, Dictionary<Guid, string>? senderNames)
    {
        var parsed = ParseMediaBody(message.Body);
        return new InboxMessageDto
        {
            Id = message.Id,
            Direction = message.Direction,
            Body = parsed.Body,
            SentAt = message.SentAt,
            IsSystemEmail = HtmlText.IsHtmlEmail(message.Body),
            SenderName = message.SenderUserId is Guid senderId
                && senderNames is not null
                && senderNames.TryGetValue(senderId, out var name)
                    ? name
                    : null,
            Media = parsed.Media
        };
    }

    private static string AppendMediaLines(
        string body,
        IReadOnlyList<(string Type, string Url, string? Name)>? mediaUrls)
    {
        if (mediaUrls is null || mediaUrls.Count == 0)
        {
            return body;
        }

        var markers = new List<string>();
        foreach (var media in mediaUrls)
        {
            var type = media.Type.Trim().ToUpperInvariant();
            var url = media.Url.Trim();
            if (type.Length == 0 || type.Contains(']') || !IsHttpUrl(url))
            {
                continue;
            }

            var name = NormalizeMediaName(media.Name);
            markers.Add(name is null
                ? $"[media:{type}] {url}"
                : $"[media:{type}] {url}\t{name}");
        }

        if (markers.Count == 0)
        {
            return body;
        }

        var content = body.TrimEnd();
        return content.Length == 0
            ? string.Join('\n', markers)
            : $"{content}\n{string.Join('\n', markers)}";
    }

    private static (string Body, List<InboxMediaDto> Media) ParseMediaBody(string body)
    {
        var bodyLines = new List<string>();
        var mediaItems = new List<InboxMediaDto>();
        foreach (var line in body.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            if (!TryParseMediaLine(line, out var media))
            {
                bodyLines.Add(line);
            }
            else if (media is not null)
            {
                mediaItems.Add(media);
            }
        }

        return (HtmlText.ToPlainText(string.Join('\n', bodyLines)), mediaItems);
    }

    private static bool TryParseMediaLine(string line, out InboxMediaDto? media)
    {
        media = null;
        var marker = line.Trim();
        if (!marker.StartsWith("[media:", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var close = marker.IndexOf(']');
        if (close <= "[media:".Length)
        {
            return false;
        }

        var type = marker["[media:".Length..close].Trim().ToUpperInvariant();
        var value = marker[(close + 1)..].TrimStart();
        var nameSeparator = value.IndexOf('\t');
        var url = (nameSeparator >= 0 ? value[..nameSeparator] : value).Trim();
        if (type.Length > 0 && IsHttpUrl(url))
        {
            media = new InboxMediaDto
            {
                Type = type,
                Url = url,
                Name = nameSeparator >= 0 ? NormalizeMediaName(value[(nameSeparator + 1)..]) : null
            };
        }

        // Marker đúng khuôn luôn bị bóc khỏi phần chữ; URL không an toàn không bao giờ thành liên kết.
        return true;
    }

    private static string WithoutMediaMarkerLines(string body) =>
        string.Join('\n', body.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n')
            .Where(line => !line.TrimStart().StartsWith("[media:", StringComparison.OrdinalIgnoreCase)));

    private static bool IsHttpUrl(string url) =>
        !url.Any(char.IsWhiteSpace)
        && Uri.TryCreate(url, UriKind.Absolute, out var parsed)
        && (parsed.Scheme == Uri.UriSchemeHttp || parsed.Scheme == Uri.UriSchemeHttps);

    private static string? NormalizeMediaName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var normalized = string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return normalized.Length > 120 ? normalized[..120] : normalized;
    }

    private static AuditLog Audit(Guid actorId, string action, Guid entityId, object? metadata) => new()
    {
        Id = Guid.NewGuid(),
        ActorUserId = actorId,
        Action = action,
        EntityType = "Conversation",
        EntityId = entityId.ToString(),
        MetadataJson = metadata is null ? null : System.Text.Json.JsonSerializer.Serialize(metadata),
        CreatedAt = DateTimeOffset.UtcNow
    };
}

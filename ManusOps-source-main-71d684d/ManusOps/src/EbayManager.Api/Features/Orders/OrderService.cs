using EbayManager.Api.BackgroundJobs;
using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.EbayAccounts;
using EbayManager.Api.Features.Finance;
using EbayManager.Api.Hubs;
using EbayManager.Api.Integrations.Ebay;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Orders;

public class OrderDto
{
    public Guid Id { get; set; }
    public Guid TeamId { get; set; }
    public Guid EbayAccountId { get; set; }
    public string? StoreName { get; set; }
    public string EbayOrderId { get; set; } = string.Empty;
    public string? BuyerUsername { get; set; }
    public decimal Total { get; set; }
    public string Currency { get; set; } = "USD";
    public string PaymentStatus { get; set; } = string.Empty;
    public string FulfillmentStatus { get; set; } = string.Empty;
    public string? ShippingSummary { get; set; }
    public DateTimeOffset OrderDate { get; set; }
    public DateTimeOffset? ShipByDate { get; set; }
    public DateTimeOffset? DeliverByDate { get; set; }
    public string PipelineStatus { get; set; } = nameof(OrderPipelineStatus.Unprocessed);
    public Guid? AssigneeUserId { get; set; }
    public string? AssigneeName { get; set; }
    public string? PaymentHoldReason { get; set; }
    public decimal? PaymentHoldAmount { get; set; }
    public DateTimeOffset? PaymentHoldExpectedRelease { get; set; }
    public string? PaymentHoldState { get; set; }
    public string? SalesRecordReference { get; set; }
    public string AdState { get; set; } = "Unknown";
    public string? ShipToPostalCode { get; set; }
    public string? ShipToCity { get; set; }
    public string? ShipToState { get; set; }
    public string? CancelState { get; set; }
    /// <summary>Tên người nhận hàng (shipTo.fullName) — hiện cạnh username như Seller Hub.</summary>
    public string? BuyerName { get; set; }
    /// <summary>Ngày thanh toán theo eBay.</summary>
    public DateTimeOffset? PaidAt { get; set; }
    /// <summary>Ghi chú người mua lúc thanh toán.</summary>
    public string? BuyerCheckoutNote { get; set; }
    /// <summary>Fulfillment kéo đơn lúc nào / ai / ghi chú — null khi chưa ai kéo.</summary>
    public DateTimeOffset? PulledAt { get; set; }
    public string? PulledByName { get; set; }
    public string? FulfillmentNote { get; set; }
    public OrderFinanceDto? Finance { get; set; }
    public OrderSettlementDto? Settlement { get; set; }
    public OrderMoneyDto? Money { get; set; }
    public List<OrderLineDto> Lines { get; set; } = [];
}

/// <summary>Đối chiếu settlement thật của MỘT đơn theo eBay order id — null khi finance sync chưa match được gì.</summary>
public class OrderSettlementDto
{
    public decimal? SaleAmount { get; set; }
    public decimal? SaleFee { get; set; }
    /// <summary>Riêng phí quảng cáo trong SaleFee (AD_FEE từ breakdown Finances) — null khi sàn không trả breakdown.</summary>
    public decimal? AdFee { get; set; }
    public decimal? SaleNet { get; set; }
    /// <summary>Ghi chú của eBay trên giao dịch SALE, ví dụ "Funds on hold, Estimated release on Oct 22" — dùng cho tooltip giữ tiền.</summary>
    public string? SaleMemo { get; set; }
    public decimal RefundAmount { get; set; }
    public decimal RefundFeeCredit { get; set; }
    public string? PayoutExternalId { get; set; }
    public string? PayoutStatus { get; set; }
    public DateTimeOffset? PayoutDate { get; set; }
    public decimal? PayoutAmount { get; set; }
    public string Currency { get; set; } = "USD";
}

public class OrderFinanceDto
{
    public decimal? ItemSubtotal { get; set; }
    public decimal? ShippingPaidByBuyer { get; set; }
    public decimal? TaxCollected { get; set; }
    public decimal? Discount { get; set; }
    public decimal? TotalReceived { get; set; }
    public decimal? MarketplaceFee { get; set; }
    public string MarketplaceFeeSource { get; set; } = nameof(FinanceSource.None);
    public decimal? ProductionCost { get; set; }
    public string ProductionCostSource { get; set; } = nameof(Entities.ProductionCostSource.None);
    public string Currency { get; set; } = "USD";
}

public class OrderMoneyDto
{
    public decimal TotalSellerReceives { get; set; }
    public decimal BuyerPaid { get; set; }
    public decimal? Tax { get; set; }
    public decimal? SellingFee { get; set; }
    public decimal? AdFee { get; set; }
    public string FeeSource { get; set; } = nameof(FinanceSource.None);
    public decimal? ShippingCostMarketplace { get; set; }
    public decimal? Net { get; set; }
    public string NetSource { get; set; } = nameof(FinanceSource.None);
    public decimal? RefundBySeller { get; set; }
    public decimal? ProductionCost { get; set; }
    public string ProductionCostSource { get; set; } = nameof(Entities.ProductionCostSource.None);
    public decimal? Profit { get; set; }
    public decimal? Margin { get; set; }
}

/// <summary>Hội thoại với người mua của đơn (OD.9): null = chưa từng nhắn, gửi tin đầu sẽ mở hội thoại mới theo listing của đơn.</summary>
public class OrderConversationDto
{
    public Guid? ConversationId { get; set; }
    public string BuyerUsername { get; set; } = string.Empty;
    public string? ListingId { get; set; }
}

public class OrderMessageRequest
{
    public string Body { get; set; } = string.Empty;
}

/// <summary>Người nhận + địa chỉ đầy đủ đọc trực tiếp từ eBay lúc mở Chi tiết đơn (đối chiếu / đặt hàng NCC); không lưu DB, không ghi log.</summary>
public class OrderShipToDto
{
    public string? FullName { get; set; }
    public string? AddressLine1 { get; set; }
    public string? AddressLine2 { get; set; }
    public string? City { get; set; }
    public string? StateOrProvince { get; set; }
    public string? PostalCode { get; set; }
    public string? CountryCode { get; set; }
    public string? ShippingServiceCode { get; set; }
}

public class OrderTimelineEntryDto
{
    public string Action { get; set; } = string.Empty;
    public string? ActorName { get; set; }
    public string? MetadataJson { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public class UpdateOrderPipelineRequest
{
    public string Status { get; set; } = string.Empty;
    public string? Note { get; set; }
}

public class AssignOrderRequest
{
    public Guid? AssigneeUserId { get; set; }
}

public class OrderLineDto
{
    public string LineItemId { get; set; } = string.Empty;
    public string? Sku { get; set; }
    public string Title { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal Price { get; set; }
    public string? ItemId { get; set; }
    public string? ImageUrl { get; set; }
    public string? TrackingNumber { get; set; }
    public string? ShippingCarrier { get; set; }
    public bool? SoldViaAdCampaign { get; set; }
    public string? VariationSummary { get; set; }
}

/// <summary>Kết quả một lượt kéo đơn: số đơn sàn trả về và số đơn mới tạo trong DB.</summary>
public class OrderSyncResult
{
    public int Fetched { get; set; }
    public int Created { get; set; }
}

public class OrderService
{
    public const string JobName = "orders";
    /// <summary>eBay Fulfillment getOrders cho tối đa 200 đơn/trang; 2 là giá trị debug cũ, làm backfill 90 ngày tốn hàng trăm call.</summary>
    public const int PageSize = 100;

    private readonly AppDbContext _db;
    private readonly IEbaySellClient _ebay;
    private readonly EbayAccountService _accounts;
    private readonly IRealtimeNotifier _realtime;
    private readonly Microsoft.Extensions.Logging.ILogger<OrderService> _logger;

    public OrderService(AppDbContext db, IEbaySellClient ebay, EbayAccountService accounts, IRealtimeNotifier realtime,
        Microsoft.Extensions.Logging.ILogger<OrderService> logger)
    {
        _db = db;
        _ebay = ebay;
        _accounts = accounts;
        _realtime = realtime;
        _logger = logger;
    }

    public async Task<IReadOnlyList<OrderDto>> ListAsync(
        User actor,
        Guid? ebayAccountId,
        string? status,
        string? search,
        DateTimeOffset? from,
        DateTimeOffset? to,
        CancellationToken cancellationToken)
    {
        var query = Visible(actor).Include(o => o.Lines).Include(o => o.EbayAccount)
            .Include(o => o.Assignee).Include(o => o.PulledBy).Include(o => o.Finance).AsQueryable();
        if (ebayAccountId is Guid accountId) query = query.Where(o => o.EbayAccountId == accountId);
        if (!string.IsNullOrWhiteSpace(status))
        {
            query = query.Where(o => o.PaymentStatus == status || o.FulfillmentStatus == status);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(o => o.EbayOrderId.Contains(term) || (o.BuyerUsername != null && o.BuyerUsername.Contains(term)));
        }

        if (from is DateTimeOffset start) query = query.Where(o => o.OrderDate >= start);
        if (to is DateTimeOffset end) query = query.Where(o => o.OrderDate <= end);

        var rows = await query.AsNoTracking().OrderByDescending(o => o.OrderDate).Take(200).ToListAsync(cancellationToken);
        var showFinance = actor.Role != UserRole.Employee;
        var dtos = rows.Select(row => ToDto(row, showFinance)).ToList();
        if (showFinance)
        {
            await ApplySettlementsAsync(rows, dtos, cancellationToken);
            for (var i = 0; i < rows.Count; i++) RefreshMoney(rows[i], dtos[i]);
        }
        return dtos;
    }

    /// <summary>Gắn settlement/payout đã match cho cả trang list bằng 2 query gộp (≤200 đơn) — không bịa, thiếu là null.</summary>
    private async Task ApplySettlementsAsync(IReadOnlyList<EbayOrder> rows, List<OrderDto> dtos, CancellationToken cancellationToken)
    {
        if (rows.Count == 0)
        {
            return;
        }

        var accountIds = rows.Select(r => r.EbayAccountId).Distinct().ToList();
        var orderIds = rows.Select(r => r.Id).ToList();
        var ebayOrderIds = rows.Select(r => r.EbayOrderId).ToList();
        var transactions = await _db.SettlementTransactions.AsNoTracking()
            .Where(t => accountIds.Contains(t.EbayAccountId) &&
                        t.MatchStatus != TransactionMatchStatus.Ignored &&
                        ((t.OrderId != null && orderIds.Contains(t.OrderId.Value)) ||
                         (t.ExternalOrderId != null && ebayOrderIds.Contains(t.ExternalOrderId))))
            .ToListAsync(cancellationToken);
        if (transactions.Count == 0)
        {
            return;
        }

        var payoutIds = transactions.Where(t => t.ExternalPayoutId != null).Select(t => t.ExternalPayoutId!).Distinct().ToList();
        var payouts = payoutIds.Count == 0
            ? []
            : await _db.Payouts.AsNoTracking()
                .Where(p => accountIds.Contains(p.EbayAccountId) && payoutIds.Contains(p.ExternalPayoutId))
                .ToListAsync(cancellationToken);

        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var matched = transactions
                .Where(t => t.EbayAccountId == row.EbayAccountId && (t.OrderId == row.Id || t.ExternalOrderId == row.EbayOrderId))
                .ToList();
            if (matched.Count == 0)
            {
                continue;
            }

            dtos[i].Settlement = BuildSettlement(matched,
                payoutId => payouts.FirstOrDefault(p => p.EbayAccountId == row.EbayAccountId && p.ExternalPayoutId == payoutId));
        }
    }

    public async Task<OrderDto> GetAsync(User actor, Guid id, CancellationToken cancellationToken)
    {
        var order = await Visible(actor).Include(o => o.Lines).Include(o => o.EbayAccount)
            .Include(o => o.Assignee).Include(o => o.PulledBy).Include(o => o.Finance)
            .AsNoTracking().FirstOrDefaultAsync(o => o.Id == id, cancellationToken);
        if (order is null)
        {
            throw new AppException(404, "Không tìm thấy đơn hàng.", "not_found");
        }

        var showFinance = actor.Role != UserRole.Employee;
        var dto = ToDto(order, showFinance);
        if (showFinance)
        {
            dto.Settlement = await SettlementAsync(order, cancellationToken);
            RefreshMoney(order, dto);
        }
        return dto;
    }

    /// <summary>Địa chỉ giao hàng đầy đủ — gọi eBay getOrder mỗi lần mở Chi tiết đơn thay vì lưu số nhà/đường của người mua.</summary>
    public async Task<OrderShipToDto> ShipToAsync(User actor, Guid id, CancellationToken cancellationToken)
    {
        var order = await Visible(actor).Include(o => o.EbayAccount)
            .FirstOrDefaultAsync(o => o.Id == id, cancellationToken);
        if (order?.EbayAccount is null)
        {
            throw new AppException(404, "Không tìm thấy đơn hàng.", "not_found");
        }

        RemoteShipTo? remote;
        try
        {
            var token = await _accounts.GetValidAccessTokenAsync(order.EbayAccount, cancellationToken);
            remote = await _ebay.GetOrderShipToAsync(token, order.EbayOrderId, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not AppException)
        {
            _logger.LogWarning("Không đọc được địa chỉ giao hàng của đơn {OrderId}: {Error}", order.EbayOrderId, ex.GetType().Name);
            throw new AppException(502, "Không đọc được địa chỉ từ eBay. Thử lại sau.", "ebay_unavailable");
        }

        if (remote is null)
        {
            throw new AppException(404, "eBay không trả địa chỉ giao hàng cho đơn này.", "ship_to_missing");
        }

        return new OrderShipToDto
        {
            FullName = remote.FullName,
            AddressLine1 = remote.AddressLine1,
            AddressLine2 = remote.AddressLine2,
            City = remote.City,
            StateOrProvince = remote.StateOrProvince,
            PostalCode = remote.PostalCode,
            CountryCode = remote.CountryCode,
            ShippingServiceCode = remote.ShippingServiceCode
        };
    }

    /// <summary>
    /// Hội thoại Member của người mua trên đúng cửa hàng; ưu tiên hội thoại về listing của đơn, rồi mới nhất.
    /// Không có → null (Chi tiết đơn mở hội thoại mới khi gửi tin đầu).
    /// </summary>
    public async Task<OrderConversationDto> ConversationAsync(User actor, Guid id, CancellationToken cancellationToken)
    {
        var order = await Visible(actor).Include(o => o.Lines).AsNoTracking().FirstOrDefaultAsync(o => o.Id == id, cancellationToken)
            ?? throw new AppException(404, "Không tìm thấy đơn hàng.", "not_found");
        var itemIds = order.Lines.Select(l => l.ItemId).Where(i => !string.IsNullOrWhiteSpace(i)).Distinct().ToList();
        var buyer = order.BuyerUsername ?? string.Empty;
        var conversation = string.IsNullOrWhiteSpace(buyer) ? null : await _db.Conversations.AsNoTracking()
            .Where(c => c.EbayAccountId == order.EbayAccountId && c.Kind == ConversationKind.Member && c.BuyerUsername == buyer)
            .OrderByDescending(c => c.ItemId != null && itemIds.Contains(c.ItemId))
            .ThenByDescending(c => c.LastMessageAt)
            .Select(c => new { c.Id })
            .FirstOrDefaultAsync(cancellationToken);
        return new OrderConversationDto { ConversationId = conversation?.Id, BuyerUsername = buyer, ListingId = itemIds.FirstOrDefault() };
    }

    /// <summary>Gửi tin đầu cho người mua khi chưa có hội thoại: eBay send_message kèm listing của đơn. Người dùng bấm Gửi — AI không tự gửi.</summary>
    public async Task<EbayAccount> StartBuyerConversationAsync(User actor, Guid id, string body, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var text = body?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            throw new AppException(400, "Nội dung tin nhắn trống.", "validation_error",
                new Dictionary<string, string[]> { ["body"] = ["Nhập nội dung."] });
        }

        var order = await Visible(actor).Include(o => o.Lines).Include(o => o.EbayAccount)
            .FirstOrDefaultAsync(o => o.Id == id, cancellationToken)
            ?? throw new AppException(404, "Không tìm thấy đơn hàng.", "not_found");
        var listingId = order.Lines.Select(l => l.ItemId).FirstOrDefault(i => !string.IsNullOrWhiteSpace(i));
        if (string.IsNullOrWhiteSpace(order.BuyerUsername) || listingId is null)
        {
            throw new AppException(409, "Đơn thiếu tài khoản người mua hoặc mã listing — nhắn từ Seller Hub.", "missing_buyer_or_listing");
        }

        var token = await _accounts.GetValidAccessTokenAsync(order.EbayAccount, cancellationToken);
        await _ebay.StartConversationAsync(token, order.BuyerUsername, listingId, text.Length > 2000 ? text[..2000] : text, cancellationToken);
        _db.AuditLogs.Add(Audit(actor.Id, "order.message", order.Id, new { listingId }));
        await _db.SaveChangesAsync(cancellationToken);
        return order.EbayAccount;
    }

    /// <summary>Gom transaction settlement đã match với đơn (theo OrderId hoặc eBay order id) + payout chứa đơn đó.</summary>
    private async Task<OrderSettlementDto?> SettlementAsync(EbayOrder order, CancellationToken cancellationToken)
    {
        var transactions = await _db.SettlementTransactions.AsNoTracking()
            .Where(t => t.EbayAccountId == order.EbayAccountId &&
                        (t.OrderId == order.Id || t.ExternalOrderId == order.EbayOrderId) &&
                        t.MatchStatus != TransactionMatchStatus.Ignored)
            .ToListAsync(cancellationToken);
        if (transactions.Count == 0)
        {
            return null;
        }

        Payout? payoutRow = null;
        var saleTransaction = transactions.FirstOrDefault(t => string.Equals(t.TransactionType, "SALE", StringComparison.OrdinalIgnoreCase));
        var payoutId = saleTransaction?.ExternalPayoutId ?? transactions.FirstOrDefault(t => t.ExternalPayoutId != null)?.ExternalPayoutId;
        if (!string.IsNullOrWhiteSpace(payoutId))
        {
            payoutRow = await _db.Payouts.AsNoTracking()
                .FirstOrDefaultAsync(p => p.EbayAccountId == order.EbayAccountId && p.ExternalPayoutId == payoutId, cancellationToken);
        }

        return BuildSettlement(transactions, _ => payoutRow);
    }

    private static decimal? AdFeeOf(SettlementTransaction? sale, List<SettlementTransaction> transactions)
    {
        var separate = transactions
            .Where(t => string.Equals(t.TransactionType, "NON_SALE_CHARGE", StringComparison.OrdinalIgnoreCase) && t.AdFeeAmount is not null)
            .Select(t => t.AdFeeAmount!.Value)
            .ToList();
        if (sale?.AdFeeAmount is null && separate.Count == 0)
        {
            return null;
        }

        return (sale?.AdFeeAmount ?? 0m) + separate.Sum();
    }

    private static OrderSettlementDto BuildSettlement(List<SettlementTransaction> transactions, Func<string, Payout?> payoutLookup)
    {
        var sale = transactions.FirstOrDefault(t => string.Equals(t.TransactionType, "SALE", StringComparison.OrdinalIgnoreCase));
        var refunds = transactions.Where(t => string.Equals(t.TransactionType, "REFUND", StringComparison.OrdinalIgnoreCase)).ToList();
        // eBay Finances API: với SALE, `amount` là số tiền ĐÃ TRỪ phí (net), `totalFeeAmount` là phí.
        // Kiểm chứng trên 25/25 đơn thật ngày 2026-09-04: amount + totalFeeAmount = tổng đơn. Trước đây app
        // trừ phí thêm lần nữa (amount − fee) nên "Thực nhận" thấp hơn thật đúng bằng phí sàn.
        // Với REFUND, `amount` âm = số tiền người bán bị trừ sau khi eBay hoàn lại phí; `totalFeeAmount` là phí được hoàn.
        var result = new OrderSettlementDto
        {
            SaleAmount = sale is null ? null : sale.Amount + (sale.FeeAmount ?? 0m),
            SaleFee = sale?.FeeAmount,
            // Phí quảng cáo = phần AD_FEE trong phí dòng SALE + phí Promoted Listings General eBay thu thành dòng NON_SALE_CHARGE riêng.
            AdFee = AdFeeOf(sale, transactions),
            SaleNet = sale?.Amount,
            SaleMemo = string.IsNullOrWhiteSpace(sale?.Memo) ? null : sale!.Memo,
            RefundAmount = refunds.Sum(t => t.Amount),
            RefundFeeCredit = refunds.Sum(t => t.FeeAmount ?? 0m),
            Currency = sale?.Currency ?? transactions[0].Currency
        };

        var payoutId = sale?.ExternalPayoutId ?? transactions.FirstOrDefault(t => t.ExternalPayoutId != null)?.ExternalPayoutId;
        if (!string.IsNullOrWhiteSpace(payoutId))
        {
            var payout = payoutLookup(payoutId);
            result.PayoutExternalId = payoutId;
            result.PayoutStatus = payout?.Status;
            result.PayoutDate = payout?.PayoutDate;
            result.PayoutAmount = payout?.Amount;
        }

        return result;
    }

    public async Task<IReadOnlyList<OrderTimelineEntryDto>> TimelineAsync(User actor, Guid id, CancellationToken cancellationToken)
    {
        var exists = await Visible(actor).AnyAsync(o => o.Id == id, cancellationToken);
        if (!exists)
        {
            throw new AppException(404, "Không tìm thấy đơn hàng.", "not_found");
        }

        var entityId = id.ToString();
        var rows = await _db.AuditLogs.AsNoTracking()
            .Where(a => a.EntityType == "EbayOrder" && a.EntityId == entityId)
            .OrderByDescending(a => a.CreatedAt)
            .Take(100)
            .ToListAsync(cancellationToken);
        var actorIds = rows.Where(a => a.ActorUserId is not null).Select(a => a.ActorUserId!.Value).Distinct().ToList();
        var names = await _db.Users.AsNoTracking()
            .Where(u => actorIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);
        return rows.Select(a => new OrderTimelineEntryDto
        {
            Action = a.Action,
            ActorName = a.ActorUserId is Guid actorId && names.TryGetValue(actorId, out var name) ? name : null,
            MetadataJson = a.MetadataJson,
            CreatedAt = a.CreatedAt
        }).ToList();
    }

    public async Task<OrderDto> UpdatePipelineAsync(User actor, Guid id, UpdateOrderPipelineRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        if (!Enum.TryParse<OrderPipelineStatus>(request.Status, true, out var status))
        {
            throw new AppException(400, "Trạng thái pipeline không hợp lệ.", "validation_error",
                new Dictionary<string, string[]> { ["status"] = ["Dùng: Unprocessed, Queued, SentToSupplier, InProduction, Shipped, Completed, Failed, Cancelled."] });
        }

        var order = await Visible(actor).Include(o => o.EbayAccount)
            .FirstOrDefaultAsync(o => o.Id == id, cancellationToken);
        if (order is null)
        {
            throw new AppException(404, "Không tìm thấy đơn hàng.", "not_found");
        }

        var previous = order.PipelineStatus;
        order.PipelineStatus = status;
        // Lần đầu rời "Chưa kéo đơn" (sang bất kỳ bước đang làm nào) = Fulfillment đã kéo đơn: ghi ngày + người.
        if (previous == OrderPipelineStatus.Unprocessed && status != OrderPipelineStatus.Unprocessed && order.PulledAt is null)
        {
            order.PulledAt = DateTimeOffset.UtcNow;
            order.PulledByUserId = actor.Id;
        }
        var note = request.Note?.Trim();
        if (!string.IsNullOrEmpty(note))
        {
            order.FulfillmentNote = note.Length > 500 ? note[..500] : note;
        }
        _db.AuditLogs.Add(Audit(actor.Id, "order.pipeline", order.Id,
            new { from = previous.ToString(), to = status.ToString(), note = request.Note }));
        await _db.SaveChangesAsync(cancellationToken);
        await _realtime.OrderUpdated(order.TeamId, new { order.Id, order.EbayOrderId }, cancellationToken);
        return await GetAsync(actor, id, cancellationToken);
    }

    public async Task<OrderDto> AssignAsync(User actor, Guid id, AssignOrderRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var order = await Visible(actor).Include(o => o.EbayAccount)
            .FirstOrDefaultAsync(o => o.Id == id, cancellationToken);
        if (order is null)
        {
            throw new AppException(404, "Không tìm thấy đơn hàng.", "not_found");
        }

        AccessRules.EnsureCanAssign(actor, request.AssigneeUserId);
        if (request.AssigneeUserId is Guid assigneeId)
        {
            var assignee = await _db.Users.FirstOrDefaultAsync(u => u.Id == assigneeId && u.IsActive, cancellationToken);
            if (assignee is null || (assignee.Role != UserRole.SystemAdmin && assignee.TeamId != order.TeamId))
            {
                throw new AppException(400, "Người phụ trách phải là thành viên đang hoạt động của team.", "validation_error",
                    new Dictionary<string, string[]> { ["assigneeUserId"] = ["Chọn user cùng team với đơn."] });
            }
        }

        var previous = order.AssigneeUserId;
        order.AssigneeUserId = request.AssigneeUserId;
        _db.AuditLogs.Add(Audit(actor.Id, "order.assign", order.Id,
            new { from = previous, to = request.AssigneeUserId }));
        await _db.SaveChangesAsync(cancellationToken);
        await _realtime.OrderUpdated(order.TeamId, new { order.Id, order.EbayOrderId }, cancellationToken);
        return await GetAsync(actor, id, cancellationToken);
    }

    /// <param name="fullBackfill">true = bỏ qua checkpoint, kéo lại 90 ngày (nút "Đồng bộ ngay"): upsert theo mã đơn nên không trùng,
    /// dùng để lấp trường mới (tên người nhận, ngày thanh toán, ghi chú) và ảnh cho đơn cũ mà không cần sửa DB tay.</param>
    public async Task<OrderSyncResult> SyncAccountAsync(EbayAccount account, CancellationToken cancellationToken, bool fullBackfill = false)
    {
        var result = new OrderSyncResult();
        var checkpoint = await _db.SyncCheckpoints
            .FirstOrDefaultAsync(c => c.EbayAccountId == account.Id && c.JobName == JobName, cancellationToken);
        // Lần sync đầu (chưa có checkpoint): kéo lùi 90 ngày để lấy đơn cũ của store mới kết nối.
        // eBay Fulfillment chỉ trả đơn trong ~2 năm; muốn sâu hơn 90 ngày thì xóa checkpoint và chỉnh số này.
        var cursor = (fullBackfill ? null : checkpoint?.CursorTime) ?? DateTimeOffset.UtcNow.AddDays(-90);
        cursor = cursor.AddMinutes(-5);
        string? offset = null;
        DateTimeOffset? newest = checkpoint?.CursorTime;
        var token = await _accounts.GetValidAccessTokenAsync(account, cancellationToken);
        var enrichment = new SyncEnrichment(token);

        do
        {
            var page = await _ebay.GetOrdersAsync(token, cursor, offset, PageSize, cancellationToken);
            foreach (var remote in page.Orders)
            {
                var created = await UpsertAsync(account, remote, enrichment, cancellationToken);
                result.Fetched++;
                if (created)
                {
                    result.Created++;
                }

                var stamp = remote.LastModified ?? remote.CreationDate;
                if (newest is null || stamp > newest)
                {
                    newest = stamp;
                }
            }

            offset = page.NextOffset;
        } while (!string.IsNullOrWhiteSpace(offset));

        await BackfillMissingImagesAsync(account, enrichment, cancellationToken);
        _logger.LogInformation("Ảnh listing lượt sync đơn {AccountId}: tra {Tried}, có ảnh {Found}, lỗi {Failed}.",
            account.Id, enrichment.ImageByItemId.Count, enrichment.ImageByItemId.Values.Count(v => v is not null), enrichment.ImageFailures);

        if (checkpoint is null)
        {
            checkpoint = new SyncCheckpoint
            {
                Id = Guid.NewGuid(),
                EbayAccountId = account.Id,
                JobName = JobName
            };
            _db.SyncCheckpoints.Add(checkpoint);
        }

        var syncedAt = DateTimeOffset.UtcNow;
        checkpoint.CursorTime = newest ?? cursor;
        SyncHealthTracker.MarkSuccess(checkpoint, syncedAt);
        account.LastSyncedAt = syncedAt;
        // Chỉ xoá lỗi của chính job đơn hàng; không xoá thông báo lỗi còn hiệu lực của job tin nhắn.
        if (account.LastError is null || !account.LastError.StartsWith("Đồng bộ tin nhắn", StringComparison.Ordinal))
        {
            account.LastError = null;
        }

        await _db.SaveChangesAsync(cancellationToken);
        return result;
    }

    /// <summary>Trạng thái phụ trợ cho MỘT lượt sync: token + cache ảnh theo legacyItemId + cầu dao ngắt khi Browse API lỗi.</summary>
    private sealed class SyncEnrichment(string token)
    {
        public string Token { get; } = token;
        public Dictionary<string, string?> ImageByItemId { get; } = new(StringComparer.OrdinalIgnoreCase);
        public bool ImagesDisabled { get; set; }
        /// <summary>Số listing tra ảnh lỗi trong lượt sync — quá 3 thì tắt tra ảnh (token/quota hỏng), còn lại bỏ qua từng cái.</summary>
        public int ImageFailures { get; set; }
    }

    /// <returns>true khi đơn mới được tạo trong DB (chưa từng sync).</returns>
    private async Task<bool> UpsertAsync(EbayAccount account, RemoteOrder remote, SyncEnrichment enrichment, CancellationToken cancellationToken)
    {
        var existing = _db.EbayOrders.Local.FirstOrDefault(o => o.EbayAccountId == account.Id && o.EbayOrderId == remote.OrderId)
            ?? await _db.EbayOrders.Include(o => o.Lines).Include(o => o.Finance)
                .FirstOrDefaultAsync(o => o.EbayAccountId == account.Id && o.EbayOrderId == remote.OrderId, cancellationToken);
        var isNew = existing is null;
        if (existing is null)
        {
            existing = new EbayOrder
            {
                Id = Guid.NewGuid(),
                TeamId = account.TeamId,
                EbayAccountId = account.Id,
                EbayOrderId = remote.OrderId
            };
            // Đơn đã ship trên eBay từ trước khi kết nối app: nhận Shipped ngay từ lần import đầu,
            // để backfill đơn cũ không hiện "quá hạn" hàng loạt. Chỉ áp cho đơn MỚI — re-sync giữ nguyên rule không ghi đè pipeline.
            if (string.Equals(remote.FulfillmentStatus, "FULFILLED", StringComparison.OrdinalIgnoreCase))
            {
                existing.PipelineStatus = OrderPipelineStatus.Shipped;
            }
            _db.EbayOrders.Add(existing);
        }

        existing.BuyerUsername = remote.BuyerUsername;
        existing.Total = remote.Total;
        existing.Currency = remote.Currency;
        existing.PaymentStatus = remote.PaymentStatus;
        existing.FulfillmentStatus = remote.FulfillmentStatus;
        existing.ShippingSummary = remote.ShippingSummary;
        existing.OrderDate = remote.CreationDate;
        existing.LastModifiedOnEbay = remote.LastModified;
        existing.SyncedAt = DateTimeOffset.UtcNow;
        existing.ShipByDate = remote.ShipByDate;
        existing.DeliverByDate = remote.DeliverByDate;
        existing.PaymentHoldReason = remote.PaymentHoldReason;
        existing.PaymentHoldAmount = remote.PaymentHoldAmount;
        existing.PaymentHoldExpectedRelease = remote.PaymentHoldExpectedRelease;
        existing.PaymentHoldState = remote.PaymentHoldState;
        existing.SalesRecordReference = remote.SalesRecordReference;
        if (!string.IsNullOrWhiteSpace(remote.ShipToPostalCode))
        {
            existing.ShipToPostalCode = remote.ShipToPostalCode;
        }
        if (!string.IsNullOrWhiteSpace(remote.ShipToCity)) existing.ShipToCity = remote.ShipToCity;
        if (!string.IsNullOrWhiteSpace(remote.ShipToState)) existing.ShipToState = remote.ShipToState;
        existing.CancelState = remote.CancelState;
        if (!string.IsNullOrWhiteSpace(remote.BuyerName)) existing.BuyerName = remote.BuyerName;
        if (remote.PaidAt is not null) existing.PaidAt = remote.PaidAt;
        if (remote.BuyerCheckoutNote is not null) existing.BuyerCheckoutNote = remote.BuyerCheckoutNote;
        // PipelineStatus là trạng thái nội bộ — re-sync không ghi đè NGƯỢC chiều (không hạ Shipped về Chưa xử lý).
        // Nhưng sàn là nguồn sự thật cho hai mốc kết thúc: eBay đã ghi nhận gửi hàng → Shipped; eBay đã hủy → Cancelled.
        // Trước đây đội Fulfillment gửi hàng ngay trên Seller Hub thì app vẫn hiện "Chưa nhận việc" mãi (L15).
        AdvancePipelineFromMarketplace(existing, remote);

        var finance = existing.Finance
            ?? _db.OrderFinances.Local.FirstOrDefault(f => f.OrderId == existing.Id)
            ?? await _db.OrderFinances.FirstOrDefaultAsync(f => f.OrderId == existing.Id, cancellationToken);
        if (finance is null)
        {
            finance = new OrderFinance { Id = Guid.NewGuid(), OrderId = existing.Id };
            _db.OrderFinances.Add(finance);
            existing.Finance = finance;
        }

        // Chỉ ghi số sàn trả về; phí sàn/COGS để null tới khi có nguồn thật (settlement / sổ giá vốn)
        finance.ItemSubtotal = remote.ItemSubtotal;
        finance.ShippingPaidByBuyer = remote.ShippingPaidByBuyer;
        finance.TaxCollected = remote.TaxCollected;
        finance.Discount = remote.Discount;
        // "Thực nhận" không gồm thuế sàn thu hộ (eBay nộp thay, không về tay người bán).
        finance.TotalReceived = remote.Total - (remote.TaxCollected ?? 0m);
        // Fulfillment chỉ cung cấp ước tính. Số đã đối chiếu từ Finances luôn được ưu tiên.
        if (remote.TotalMarketplaceFee is decimal estimatedFee && finance.MarketplaceFeeSource != FinanceSource.Settled)
        {
            finance.MarketplaceFee = estimatedFee;
            finance.MarketplaceFeeSource = FinanceSource.Estimated;
        }
        finance.Currency = remote.Currency;
        finance.UpdatedAt = DateTimeOffset.UtcNow;

        foreach (var line in remote.Lines)
        {
            var existingLine = existing.Lines.FirstOrDefault(l => l.LineItemId == line.LineItemId);
            if (existingLine is not null)
            {
                // Backfill legacyItemId cho line cũ (đơn sync trước khi có cột này)
                existingLine.ItemId ??= line.ItemId;
                existingLine.SoldViaAdCampaign = line.SoldViaAdCampaign;
                existingLine.VariationSummary = line.VariationSummary;
                continue;
            }

            var entity = new EbayOrderLine
            {
                Id = Guid.NewGuid(),
                OrderId = existing.Id,
                LineItemId = line.LineItemId,
                Sku = line.Sku,
                Title = line.Title,
                Quantity = line.Quantity,
                Price = line.Price,
                SoldViaAdCampaign = line.SoldViaAdCampaign,
                VariationSummary = line.VariationSummary,
                ItemId = line.ItemId
            };
            // EF gotcha: Add tường minh vào Set trước khi add qua navigation của parent đã tracked
            _db.EbayOrderLines.Add(entity);
            existing.Lines.Add(entity);
        }

        await EnrichImagesAsync(existing, enrichment, cancellationToken);
        await EnrichTrackingAsync(existing, remote, enrichment, cancellationToken);

        await _realtime.OrderUpdated(account.TeamId, new { existing.Id, existing.EbayOrderId }, cancellationToken);
        return isNew;
    }

    /// <summary>Listing đã thử tra ảnh mà không có (404/không trường ảnh) — không tra lại trong 6 giờ để khỏi gọi Browse vô ích.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, DateTimeOffset> ImageMissCache = new(StringComparer.OrdinalIgnoreCase);
    private const int ImageBackfillPerRun = 25;

    /// <summary>
    /// Đơn cũ không được sync lại (chỉ kéo đơn "sửa sau checkpoint") nên ảnh thiếu sẽ thiếu mãi. Sau mỗi lượt, tra thêm
    /// tối đa 25 dòng đơn 90 ngày còn thiếu ảnh của cửa hàng này.
    /// </summary>
    private async Task BackfillMissingImagesAsync(EbayAccount account, SyncEnrichment enrichment, CancellationToken cancellationToken)
    {
        if (enrichment.ImagesDisabled) return;
        var since = DateTimeOffset.UtcNow.AddDays(-90);
        var lines = await _db.EbayOrderLines
            .Where(l => l.Order.EbayAccountId == account.Id && l.ImageUrl == null && l.ItemId != null && l.Order.OrderDate >= since)
            .OrderByDescending(l => l.Order.OrderDate)
            .Take(ImageBackfillPerRun * 4)
            .ToListAsync(cancellationToken);
        var tried = 0;
        foreach (var line in lines)
        {
            var itemId = line.ItemId!;
            if (ImageMissCache.TryGetValue(itemId, out var missedAt) && missedAt > DateTimeOffset.UtcNow.AddHours(-6)) continue;
            if (!enrichment.ImageByItemId.TryGetValue(itemId, out var imageUrl))
            {
                if (tried >= ImageBackfillPerRun) break;
                tried++;
                try
                {
                    imageUrl = await _ebay.GetItemImageByLegacyIdAsync(enrichment.Token, itemId, cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    enrichment.ImageFailures++;
                    _logger.LogWarning(ex, "Backfill ảnh listing {ItemId} lỗi ({Count}/3).", itemId, enrichment.ImageFailures);
                    imageUrl = null;
                    if (enrichment.ImageFailures >= 3) { enrichment.ImagesDisabled = true; break; }
                }
                enrichment.ImageByItemId[itemId] = imageUrl;
                if (imageUrl is null) ImageMissCache[itemId] = DateTimeOffset.UtcNow;
            }
            if (!string.IsNullOrWhiteSpace(imageUrl)) line.ImageUrl = imageUrl;
        }
    }

    /// <summary>Ảnh listing qua Browse API theo legacyItemId — cache trong lượt sync; lỗi từng listing bỏ qua,
    /// chỉ ngắt sau 3 lỗi (không để Browse API hỏng làm gãy order sync; ảnh thiếu để null, UI ẩn).</summary>
    private async Task EnrichImagesAsync(EbayOrder order, SyncEnrichment enrichment, CancellationToken cancellationToken)
    {
        if (enrichment.ImagesDisabled)
        {
            return;
        }

        foreach (var line in order.Lines.Where(l => l.ImageUrl is null && !string.IsNullOrWhiteSpace(l.ItemId)))
        {
            var itemId = line.ItemId!;
            if (!enrichment.ImageByItemId.TryGetValue(itemId, out var imageUrl))
            {
                try
                {
                    imageUrl = await _ebay.GetItemImageByLegacyIdAsync(enrichment.Token, itemId, cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Một listing lỗi không được làm mất ảnh của mọi đơn còn lại; chỉ tắt khi lỗi liên tiếp (token/quota).
                    enrichment.ImageFailures++;
                    _logger.LogWarning(ex, "Không lấy được ảnh listing {ItemId} qua Browse API (lỗi {Count}/3 trong lượt sync).", itemId, enrichment.ImageFailures);
                    enrichment.ImageByItemId[itemId] = null;
                    if (enrichment.ImageFailures >= 3)
                    {
                        enrichment.ImagesDisabled = true;
                        return;
                    }
                    continue;
                }

                enrichment.ImageByItemId[itemId] = imageUrl;
            }

            if (!string.IsNullOrWhiteSpace(imageUrl))
            {
                line.ImageUrl = imageUrl;
            }
        }
    }

    /// <summary>Tracking từ shipping_fulfillment — chỉ gọi khi đơn có fulfillmentHrefs. Sàn là nguồn sự thật: ghi đè.</summary>
    private async Task EnrichTrackingAsync(EbayOrder order, RemoteOrder remote, SyncEnrichment enrichment, CancellationToken cancellationToken)
    {
        if (!remote.HasFulfillments || order.Lines.Count == 0)
        {
            return;
        }

        IReadOnlyList<RemoteShipment> shipments;
        try
        {
            shipments = await _ebay.GetShippingFulfillmentsAsync(enrichment.Token, order.EbayOrderId, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Không lấy được shipping fulfillment của đơn {OrderId}.", order.EbayOrderId);
            return;
        }

        foreach (var shipment in shipments)
        {
            if (string.IsNullOrWhiteSpace(shipment.TrackingNumber))
            {
                continue;
            }

            // Shipment không kê line nào = phủ cả đơn
            var targets = shipment.LineItemIds.Count == 0
                ? order.Lines
                : order.Lines.Where(l => shipment.LineItemIds.Contains(l.LineItemId));
            foreach (var line in targets)
            {
                line.TrackingNumber = shipment.TrackingNumber;
                line.ShippingCarrier = shipment.Carrier;
            }
        }
    }

    private IQueryable<EbayOrder> Visible(User actor)
    {
        var query = _db.EbayOrders.AsQueryable();
        if (actor.Role == UserRole.SystemAdmin) return query;
        if (actor.Role is UserRole.TeamAdmin or UserRole.Accountant)
        {
            return actor.TeamId is null ? query.Where(_ => false) : query.Where(o => o.TeamId == actor.TeamId);
        }

        return query.Where(o => o.EbayAccount.Assignments.Any(a => a.UserId == actor.Id));
    }

    private static OrderDto ToDto(EbayOrder order, bool showFinance) => new()
    {
        Id = order.Id,
        TeamId = order.TeamId,
        EbayAccountId = order.EbayAccountId,
        StoreName = order.EbayAccount?.StoreName ?? order.EbayAccount?.Username,
        EbayOrderId = order.EbayOrderId,
        BuyerUsername = order.BuyerUsername,
        Total = order.Total,
        Currency = order.Currency,
        PaymentStatus = order.PaymentStatus,
        FulfillmentStatus = order.FulfillmentStatus,
        ShippingSummary = order.ShippingSummary,
        OrderDate = order.OrderDate,
        ShipByDate = order.ShipByDate,
        DeliverByDate = order.DeliverByDate,
        PipelineStatus = order.PipelineStatus.ToString(),
        AssigneeUserId = order.AssigneeUserId,
        AssigneeName = order.Assignee?.DisplayName,
        PaymentHoldReason = showFinance ? order.PaymentHoldReason : null,
        PaymentHoldAmount = showFinance ? order.PaymentHoldAmount : null,
        PaymentHoldExpectedRelease = showFinance ? order.PaymentHoldExpectedRelease : null,
        PaymentHoldState = showFinance ? order.PaymentHoldState : null,
        SalesRecordReference = order.SalesRecordReference,
        ShipToPostalCode = order.ShipToPostalCode,
        ShipToCity = order.ShipToCity,
        ShipToState = order.ShipToState,
        CancelState = order.CancelState,
        BuyerName = order.BuyerName,
        PaidAt = order.PaidAt,
        BuyerCheckoutNote = order.BuyerCheckoutNote,
        PulledAt = order.PulledAt,
        PulledByName = order.PulledBy?.DisplayName,
        FulfillmentNote = order.FulfillmentNote,
        Finance = !showFinance || order.Finance is null ? null : new OrderFinanceDto
        {
            ItemSubtotal = order.Finance.ItemSubtotal,
            ShippingPaidByBuyer = order.Finance.ShippingPaidByBuyer,
            TaxCollected = order.Finance.TaxCollected,
            Discount = order.Finance.Discount,
            TotalReceived = order.Finance.TotalReceived,
            MarketplaceFee = order.Finance.MarketplaceFee,
            MarketplaceFeeSource = order.Finance.MarketplaceFeeSource.ToString(),
            ProductionCost = order.Finance.ProductionCost,
            ProductionCostSource = order.Finance.ProductionCostSource.ToString(),
            Currency = order.Finance.Currency
        },
        Lines = order.Lines.Select(l => new OrderLineDto
        {
            LineItemId = l.LineItemId,
            Sku = l.Sku,
            Title = l.Title,
            Quantity = l.Quantity,
            Price = l.Price,
            ItemId = l.ItemId,
            ImageUrl = l.ImageUrl,
            TrackingNumber = l.TrackingNumber,
            ShippingCarrier = l.ShippingCarrier,
            SoldViaAdCampaign = l.SoldViaAdCampaign,
            VariationSummary = l.VariationSummary
        }).ToList()
    };

    private static void RefreshMoney(EbayOrder order, OrderDto dto)
    {
        var adFee = dto.Settlement?.AdFee;
        decimal? refundBySeller = dto.Settlement is null ? null : Math.Abs(dto.Settlement.RefundAmount);
        var result = FinanceMath.ForOrderDisplay(order.Finance, order.Total, adFee, refundBySeller);
        dto.Money = new OrderMoneyDto
        {
            TotalSellerReceives = result.TotalSellerReceives,
            BuyerPaid = result.BuyerPaid,
            Tax = result.Tax,
            SellingFee = result.SellingFee,
            AdFee = result.AdFee,
            FeeSource = result.FeeSource.ToString(),
            ShippingCostMarketplace = result.ShippingCostMarketplace,
            Net = result.Net,
            NetSource = result.NetSource.ToString(),
            RefundBySeller = result.RefundBySeller,
            ProductionCost = result.ProductionCost,
            ProductionCostSource = result.ProductionCostSource.ToString(),
            Profit = result.Profit,
            Margin = result.Margin
        };
        dto.AdState = order.Lines.Any(line => line.SoldViaAdCampaign == true) || adFee > 0m
            ? "Yes"
            : order.Lines.Count > 0 && order.Lines.All(line => line.SoldViaAdCampaign == false) && (adFee is null or 0m)
                ? "No" : "Unknown";
    }

    /// <summary>Trạng thái nội bộ còn "đang làm" — được phép tự tiến lên theo sàn; Shipped/Completed/Cancelled/Failed thì để yên.</summary>
    private static bool IsOpenPipeline(OrderPipelineStatus status) =>
        status is OrderPipelineStatus.Unprocessed or OrderPipelineStatus.Queued
            or OrderPipelineStatus.SentToSupplier or OrderPipelineStatus.InProduction;

    /// <summary>
    /// Sàn báo đã gửi (orderFulfillmentStatus = FULFILLED) hoặc đã hủy (cancelState = CANCELED) thì tự tiến quy trình nội bộ,
    /// ghi lịch sử với actor = hệ thống. Không bao giờ hạ cấp và không đụng đơn đã Completed/Failed.
    /// </summary>
    private void AdvancePipelineFromMarketplace(EbayOrder order, RemoteOrder remote)
    {
        if (!IsOpenPipeline(order.PipelineStatus)) return;
        OrderPipelineStatus? next = null;
        if (string.Equals(remote.CancelState, "CANCELED", StringComparison.OrdinalIgnoreCase))
        {
            next = OrderPipelineStatus.Cancelled;
        }
        else if (string.Equals(remote.FulfillmentStatus, "FULFILLED", StringComparison.OrdinalIgnoreCase))
        {
            next = OrderPipelineStatus.Shipped;
        }
        if (next is null || next == order.PipelineStatus) return;

        var from = order.PipelineStatus;
        order.PipelineStatus = next.Value;
        _db.AuditLogs.Add(Audit(null, "order.pipeline", order.Id,
            new { from = from.ToString(), to = next.Value.ToString(), by = "sync", reason = next == OrderPipelineStatus.Cancelled ? "eBay cancelState=CANCELED" : "eBay orderFulfillmentStatus=FULFILLED" }));
    }

    private static AuditLog Audit(Guid? actorId, string action, Guid entityId, object? metadata = null) => new()
    {
        Id = Guid.NewGuid(),
        ActorUserId = actorId,
        Action = action,
        EntityType = "EbayOrder",
        EntityId = entityId.ToString(),
        MetadataJson = metadata is null ? null : System.Text.Json.JsonSerializer.Serialize(metadata),
        CreatedAt = DateTimeOffset.UtcNow
    };
}

[Microsoft.AspNetCore.Mvc.ApiController]
public class OrdersController : Microsoft.AspNetCore.Mvc.ControllerBase
{
    private readonly OrderService _orders;
    private readonly CurrentUserService _currentUser;

    private readonly Features.Inbox.InboxService _inbox;

    public OrdersController(OrderService orders, CurrentUserService currentUser, Features.Inbox.InboxService inbox)
    {
        _orders = orders;
        _currentUser = currentUser;
        _inbox = inbox;
    }

    [Microsoft.AspNetCore.Mvc.HttpGet("/api/orders/{id:guid}/conversation")]
    [Microsoft.AspNetCore.Authorization.Authorize]
    public async Task<Microsoft.AspNetCore.Mvc.ActionResult<OrderConversationDto>> Conversation(Guid id, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _orders.ConversationAsync(actor, id, cancellationToken));
    }

    /// <summary>Tin đầu cho người mua chưa có hội thoại; đã có hội thoại thì giao diện trả lời qua /api/inbox/{id}/reply.</summary>
    [Microsoft.AspNetCore.Mvc.HttpPost("/api/orders/{id:guid}/message")]
    [Microsoft.AspNetCore.Authorization.Authorize]
    public async Task<Microsoft.AspNetCore.Mvc.ActionResult<OrderConversationDto>> Message(
        Guid id,
        [Microsoft.AspNetCore.Mvc.FromBody] OrderMessageRequest request,
        CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        var existing = await _orders.ConversationAsync(actor, id, cancellationToken);
        if (existing.ConversationId is Guid conversationId)
        {
            await _inbox.ReplyAsync(actor, conversationId, request.Body, cancellationToken);
            return Ok(existing);
        }

        var account = await _orders.StartBuyerConversationAsync(actor, id, request.Body, cancellationToken);
        // Kéo hộp thư ngay để hội thoại mới hiện trong bảng nhắn; lỗi đồng bộ không làm hỏng việc đã gửi.
        try { await _inbox.SyncAccountAsync(account, cancellationToken); } catch (Exception ex) when (ex is not OperationCanceledException) { }
        return Ok(await _orders.ConversationAsync(actor, id, cancellationToken));
    }

    [Microsoft.AspNetCore.Mvc.HttpGet("/api/orders")]
    [Microsoft.AspNetCore.Authorization.Authorize]
    public async Task<Microsoft.AspNetCore.Mvc.ActionResult<IReadOnlyList<OrderDto>>> List(
        [Microsoft.AspNetCore.Mvc.FromQuery] Guid? ebayAccountId,
        [Microsoft.AspNetCore.Mvc.FromQuery] string? status,
        [Microsoft.AspNetCore.Mvc.FromQuery] string? search,
        [Microsoft.AspNetCore.Mvc.FromQuery] DateTimeOffset? from,
        [Microsoft.AspNetCore.Mvc.FromQuery] DateTimeOffset? to,
        CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _orders.ListAsync(actor, ebayAccountId, status, search, from, to, cancellationToken));
    }

    [Microsoft.AspNetCore.Mvc.HttpGet("/api/orders/{id:guid}")]
    [Microsoft.AspNetCore.Authorization.Authorize]
    public async Task<Microsoft.AspNetCore.Mvc.ActionResult<OrderDto>> Get(Guid id, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _orders.GetAsync(actor, id, cancellationToken));
    }

    [Microsoft.AspNetCore.Mvc.HttpGet("/api/orders/{id:guid}/timeline")]
    [Microsoft.AspNetCore.Authorization.Authorize]
    public async Task<Microsoft.AspNetCore.Mvc.ActionResult<IReadOnlyList<OrderTimelineEntryDto>>> Timeline(Guid id, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _orders.TimelineAsync(actor, id, cancellationToken));
    }

    [Microsoft.AspNetCore.Mvc.HttpGet("/api/orders/{id:guid}/ship-to")]
    [Microsoft.AspNetCore.Authorization.Authorize]
    public async Task<Microsoft.AspNetCore.Mvc.ActionResult<OrderShipToDto>> ShipTo(Guid id, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _orders.ShipToAsync(actor, id, cancellationToken));
    }

    [Microsoft.AspNetCore.Mvc.HttpPut("/api/orders/{id:guid}/pipeline")]
    [Microsoft.AspNetCore.Authorization.Authorize]
    public async Task<Microsoft.AspNetCore.Mvc.ActionResult<OrderDto>> UpdatePipeline(
        Guid id,
        [Microsoft.AspNetCore.Mvc.FromBody] UpdateOrderPipelineRequest request,
        CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _orders.UpdatePipelineAsync(actor, id, request, cancellationToken));
    }

    [Microsoft.AspNetCore.Mvc.HttpPut("/api/orders/{id:guid}/assignee")]
    [Microsoft.AspNetCore.Authorization.Authorize]
    public async Task<Microsoft.AspNetCore.Mvc.ActionResult<OrderDto>> Assign(
        Guid id,
        [Microsoft.AspNetCore.Mvc.FromBody] AssignOrderRequest request,
        CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _orders.AssignAsync(actor, id, request, cancellationToken));
    }
}

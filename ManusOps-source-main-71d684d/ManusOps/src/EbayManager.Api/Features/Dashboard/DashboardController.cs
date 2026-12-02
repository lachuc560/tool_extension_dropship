using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Analytics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Dashboard;

public class DashboardSummaryDto
{
    public int Products { get; set; }
    public int DropshipProducts { get; set; }
    public int PodProducts { get; set; }
    public int ActiveListings { get; set; }
    public int DropshipListings { get; set; }
    public int PodListings { get; set; }
    public int FailedListings { get; set; }
    public int NewOrders { get; set; }
    public decimal Revenue30Days { get; set; }
    public int UnreadMessages { get; set; }
    public decimal AverageOrderValue { get; set; }
    public decimal FulfillmentRate { get; set; }
    public int PendingFulfillment { get; set; }
    public int SyncedListings { get; set; }
    public decimal? OrdersChangePct { get; set; }
    public decimal? RevenueChangePct { get; set; }
    public decimal? AovChangePct { get; set; }
    public decimal? ListingsChangePct { get; set; }
    public decimal? ProfitChangePct { get; set; }
    /// <summary>Số kỳ trước (cùng độ dài) — null khi kỳ trước không có đơn, UI ẩn phần so sánh.</summary>
    public int? PreviousOrders { get; set; }
    public decimal? PreviousRevenue { get; set; }
    public decimal? PreviousProfit { get; set; }
    /// <summary>Null khi người xem không có quyền tài chính (Nhân viên) — UI không được hiện 0.</summary>
    public decimal? NetProfit { get; set; }
    public decimal? ProfitMargin { get; set; }
    public decimal? Cogs { get; set; }
    public int MissingCogsLines { get; set; }
    public bool FinanceVisible { get; set; } = true;
    public bool ProfitEstimated { get; set; } = true;
    public int Days { get; set; } = 30;
    public List<StoreStatusDto> Stores { get; set; } = [];
    public List<OrderTrendPointDto> OrderTrend { get; set; } = [];
    public List<RecentOrderDto> RecentOrders { get; set; } = [];
    public List<ShopBreakdownDto> ShopBreakdown { get; set; } = [];
    public List<PipelineStepDto> Pipeline { get; set; } = [];
    public List<ListingActivityDto> ListingActivity { get; set; } = [];
    public List<StaffRankDto> StaffRanking { get; set; } = [];
    public List<DashboardAlertDto> Alerts { get; set; } = [];
}

public class ShopBreakdownDto
{
    public Guid ShopId { get; set; }
    public string Name { get; set; } = string.Empty;
    public int Orders { get; set; }
    public decimal Revenue { get; set; }
    public decimal SharePct { get; set; }
}

public class PipelineStepDto
{
    public string Key { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public int Count { get; set; }
}

public class ListingActivityDto
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Sku { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string? LastError { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public class StaffRankDto
{
    public Guid UserId { get; set; }
    public string Name { get; set; } = string.Empty;
    public int Listings { get; set; }
    public int Orders { get; set; }
    public decimal Revenue { get; set; }
}

public class DashboardAlertDto
{
    public string Id { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Href { get; set; } = string.Empty;
    public DateTimeOffset At { get; set; }
}

public class OrderTrendPointDto
{
    public string Date { get; set; } = string.Empty;
    public int Orders { get; set; }
    public decimal Revenue { get; set; }
    /// <summary>Lợi nhuận ước tính trong ngày = doanh thu − giá vốn ĐÃ BIẾT (cùng cách tính với NetProfit).</summary>
    public decimal? Profit { get; set; }
}

public class RecentOrderDto
{
    public Guid Id { get; set; }
    public string EbayOrderId { get; set; } = string.Empty;
    public string? BuyerUsername { get; set; }
    public string Title { get; set; } = string.Empty;
    public decimal Total { get; set; }
    public string Currency { get; set; } = "USD";
    public string FulfillmentStatus { get; set; } = string.Empty;
    public string? StoreName { get; set; }
    public DateTimeOffset OrderDate { get; set; }
    public int Quantity { get; set; }
    public string? Sku { get; set; }
}

public class StoreStatusDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTimeOffset? LastSyncedAt { get; set; }
    public string? LastError { get; set; }
}

[ApiController]
[Route("api/dashboard")]
[Authorize]
public class DashboardController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly CurrentUserService _currentUser;

    public DashboardController(AppDbContext db, CurrentUserService currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    [HttpGet("summary")]
    public async Task<ActionResult<DashboardSummaryDto>> Summary(
        [FromQuery] int days = 30,
        [FromQuery] Guid? shopId = null,
        [FromQuery] Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        days = Math.Clamp(days, 7, 90);
        var products = ScopedProducts(actor);
        var listings = ScopedListings(actor);
        var orders = ScopedOrders(actor);
        var conversations = ScopedConversations(actor);
        var stores = ScopedStores(actor);
        if (shopId is Guid sid)
        {
            listings = listings.Where(l => l.EbayAccountId == sid);
            orders = orders.Where(o => o.EbayAccountId == sid);
            stores = stores.Where(a => a.Id == sid);
            conversations = conversations.Where(c => c.EbayAccountId == sid);
        }

        if (userId is Guid uid)
        {
            listings = listings.Where(l => l.CreatedByUserId == uid);
        }

        var now = DateTimeOffset.UtcNow;
        var since = now.AddDays(-days);
        var previousSince = since.AddDays(-days);
        var currentOrders = await orders.AsNoTracking()
            .Include(o => o.Lines)
            .Include(o => o.EbayAccount)
            .Where(o => o.OrderDate >= since)
            .ToListAsync(cancellationToken);
        // Kỳ trước tải kèm lines để tính lợi nhuận kỳ trước THẬT (trước đây so nhầm với doanh thu kỳ trước)
        var previousOrders = await orders.AsNoTracking()
            .Include(o => o.Lines)
            .Where(o => o.OrderDate >= previousSince && o.OrderDate < since)
            .ToListAsync(cancellationToken);
        var previousRevenue = previousOrders.Sum(o => o.Total);
        var previousCount = previousOrders.Count;
        var currentCount = currentOrders.Count;
        var currentRevenue = currentOrders.Sum(o => o.Total);
        var currentAov = currentCount == 0 ? 0 : currentRevenue / currentCount;
        var previousAov = previousCount == 0 ? 0 : previousRevenue / previousCount;
        var pending = currentOrders.Count(o => o.FulfillmentStatus is "NOT_STARTED" or "IN_PROGRESS" or "UNKNOWN");
        var failedOrders = currentOrders.Count(o => o.FulfillmentStatus is "FAILED" or "CANCELLED");
        var fulfilled = currentOrders.Count(o => o.FulfillmentStatus is "FULFILLED" or "COMPLETED");
        var activeListings = await listings.CountAsync(l => l.Status == ListingStatus.Published, cancellationToken);
        var previousActive = await listings.CountAsync(
            l => l.Status == ListingStatus.Published && l.PublishedAt != null && l.PublishedAt < since,
            cancellationToken);

        // Nhân viên không có quyền tài chính: không tải giá vốn, không trả lợi nhuận/COGS/doanh thu theo nhân sự.
        var financeVisible = actor.Role != UserRole.Employee;
        var skuCosts = await (financeVisible ? products : products.Where(_ => false)).AsNoTracking()
            .Select(p => new { p.Sku, p.CostPrice })
            .ToListAsync(cancellationToken);
        var costBySku = skuCosts
            .GroupBy(p => p.Sku, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().CostPrice, StringComparer.OrdinalIgnoreCase);
        // Giá vốn ĐÃ BIẾT theo SKU — dùng chung một hàm cho kỳ này, kỳ trước và từng ngày để số khớp nhau
        (decimal Cogs, int Missing) CogsFor(IEnumerable<EbayOrderLine> lines)
        {
            var total = 0m;
            var missing = 0;
            foreach (var line in lines)
            {
                if (!string.IsNullOrWhiteSpace(line.Sku) && costBySku.TryGetValue(line.Sku, out var cost) && cost is decimal known)
                {
                    total += known * line.Quantity;
                }
                else
                {
                    missing++;
                }
            }

            return (total, missing);
        }

        var (cogs, missingCogs) = CogsFor(currentOrders.SelectMany(o => o.Lines));
        var netProfit = currentRevenue - cogs;
        var previousCogs = CogsFor(previousOrders.SelectMany(o => o.Lines)).Cogs;
        var previousProfit = previousRevenue - previousCogs;
        var profitEstimated = true;

        // Chuỗi theo ngày cho biểu đồ — trọn kỳ (7/30/90 ngày), kèm lợi nhuận ước tính từng ngày
        var trendStart = now.AddDays(-(days - 1)).UtcDateTime.Date;
        var trend = Enumerable.Range(0, days)
            .Select(offset => trendStart.AddDays(offset))
            .Select(day =>
            {
                var slice = currentOrders.Where(o => o.OrderDate.UtcDateTime.Date == day).ToList();
                var revenue = slice.Sum(o => o.Total);
                return new OrderTrendPointDto
                {
                    Date = day.ToString("yyyy-MM-dd"),
                    Orders = slice.Count,
                    Revenue = revenue,
                    Profit = financeVisible ? decimal.Round(revenue - CogsFor(slice.SelectMany(o => o.Lines)).Cogs, 2) : null
                };
            })
            .ToList();

        var shopGroups = currentOrders
            .GroupBy(o => new { o.EbayAccountId, Name = o.EbayAccount?.StoreName ?? o.EbayAccount?.Username ?? o.EbayAccountId.ToString() })
            .Select(g => new ShopBreakdownDto
            {
                ShopId = g.Key.EbayAccountId,
                Name = g.Key.Name ?? "Shop",
                Orders = g.Count(),
                Revenue = g.Sum(o => o.Total),
                SharePct = currentCount == 0 ? 0 : decimal.Round(100m * g.Count() / currentCount, 1)
            })
            .OrderByDescending(g => g.Revenue)
            .ToList();

        var listingRows = await listings.AsNoTracking()
            .Include(l => l.Product)
            .OrderByDescending(l => l.UpdatedAt)
            .Take(8)
            .ToListAsync(cancellationToken);

        var staff = await listings.AsNoTracking()
            .Where(l => l.CreatedAt >= since)
            .GroupBy(l => l.CreatedByUserId)
            .Select(g => new { UserId = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        // Ranking nhân viên (UI-11): listing, đơn, doanh thu THẬT theo người làm listing (ListingAttribution) — không theo shop / người phụ trách đơn
        var creators = await ListingAttribution.BuildAsync(_db, currentOrders, cancellationToken);
        var staffOrders = currentOrders
            .Where(o => creators.GetValueOrDefault(o.Id) is not null)
            .GroupBy(o => creators[o.Id]!.Value)
            .ToDictionary(g => g.Key, g => new { Orders = g.Count(), Revenue = g.Sum(o => o.Total) });
        var staffIds = staff.Select(s => s.UserId).Union(staffOrders.Keys).ToList();
        var staffUsers = staffIds.Count == 0
            ? new Dictionary<Guid, User>()
            : await _db.Users.AsNoTracking()
                .Where(u => staffIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, cancellationToken);
        var listingsByStaff = staff.ToDictionary(s => s.UserId, s => s.Count);

        var failedListings = await listings.AsNoTracking()
            .Where(l => l.Status == ListingStatus.Failed)
            .OrderByDescending(l => l.UpdatedAt)
            .Take(5)
            .Select(l => new { l.Id, l.Sku, l.LastError, l.UpdatedAt, l.Channel })
            .ToListAsync(cancellationToken);
        var reconnectStores = await stores.AsNoTracking()
            .Where(a => a.Status == EbayAccountStatus.NeedsReconnect)
            .Select(a => new { a.Id, Name = a.StoreName ?? a.Username ?? a.EbayUserId, a.LastSyncedAt })
            .ToListAsync(cancellationToken);
        var unread = await conversations.AsNoTracking()
            .Where(c => c.Unread)
            .OrderByDescending(c => c.LastMessageAt)
            .Take(5)
            .Select(c => new { c.Id, c.BuyerUsername, c.LastMessageAt })
            .ToListAsync(cancellationToken);

        var alerts = new List<DashboardAlertDto>();
        alerts.AddRange(failedListings.Select(l => new DashboardAlertDto
        {
            Id = $"listing-{l.Id}",
            Kind = "listing",
            Title = $"Listing {l.Sku} failed: {l.LastError ?? "eBay từ chối"}",
            Href = l.Channel == CatalogChannel.Pod ? $"/pod/listings/{l.Id}" : $"/dropship/listings/{l.Id}",
            At = l.UpdatedAt
        }));
        alerts.AddRange(reconnectStores.Select(s => new DashboardAlertDto
        {
            Id = $"shop-{s.Id}",
            Kind = "shop",
            Title = $"Store {s.Name} cần reconnect OAuth",
            Href = "/ebay-accounts",
            At = s.LastSyncedAt ?? now
        }));
        alerts.AddRange(unread.Select(c => new DashboardAlertDto
        {
            Id = $"inbox-{c.Id}",
            Kind = "inbox",
            Title = $"Tin chưa đọc từ {c.BuyerUsername}",
            Href = "/inbox",
            At = c.LastMessageAt
        }));

        var dto = new DashboardSummaryDto
        {
            Days = days,
            Products = await products.CountAsync(cancellationToken),
            DropshipProducts = await products.CountAsync(p => p.Channel == CatalogChannel.Dropship, cancellationToken),
            PodProducts = await products.CountAsync(p => p.Channel == CatalogChannel.Pod, cancellationToken),
            ActiveListings = activeListings,
            DropshipListings = await listings.CountAsync(l => l.Channel == CatalogChannel.Dropship && l.Status == ListingStatus.Published, cancellationToken),
            PodListings = await listings.CountAsync(l => l.Channel == CatalogChannel.Pod && l.Status == ListingStatus.Published, cancellationToken),
            FailedListings = await listings.CountAsync(l => l.Status == ListingStatus.Failed, cancellationToken),
            NewOrders = currentCount,
            Revenue30Days = currentRevenue,
            UnreadMessages = await conversations.CountAsync(c => c.Unread, cancellationToken),
            AverageOrderValue = decimal.Round(currentAov, 2),
            FulfillmentRate = currentCount == 0 ? 0 : decimal.Round(100m * fulfilled / currentCount, 1),
            PendingFulfillment = pending,
            SyncedListings = await listings.CountAsync(l => l.LastSyncedAt != null, cancellationToken),
            OrdersChangePct = Percent(currentCount, previousCount),
            RevenueChangePct = Percent(currentRevenue, previousRevenue),
            AovChangePct = Percent(currentAov, previousAov),
            ListingsChangePct = Percent(activeListings, previousActive),
            ProfitChangePct = financeVisible ? Percent(netProfit, previousProfit) : null,
            PreviousOrders = previousCount > 0 ? previousCount : null,
            PreviousRevenue = previousCount > 0 ? decimal.Round(previousRevenue, 2) : null,
            PreviousProfit = financeVisible && previousCount > 0 ? decimal.Round(previousProfit, 2) : null,
            NetProfit = financeVisible ? decimal.Round(netProfit, 2) : null,
            Cogs = financeVisible ? decimal.Round(cogs, 2) : null,
            MissingCogsLines = financeVisible ? missingCogs : 0,
            ProfitEstimated = profitEstimated,
            FinanceVisible = financeVisible,
            ProfitMargin = !financeVisible ? null : currentRevenue == 0 ? 0 : decimal.Round(100m * netProfit / currentRevenue, 1),
            Stores = await stores.AsNoTracking()
                .Where(a => a.Status != EbayAccountStatus.Disconnected)
                .Select(a => new StoreStatusDto
                {
                    Id = a.Id,
                    Name = a.StoreName ?? a.Username ?? a.EbayUserId,
                    Status = a.Status.ToString(),
                    LastSyncedAt = a.LastSyncedAt,
                    LastError = a.LastError
                })
                .ToListAsync(cancellationToken),
            OrderTrend = trend,
            RecentOrders = currentOrders
                .OrderByDescending(o => o.OrderDate)
                .Take(8)
                .Select(o => new RecentOrderDto
                {
                    Id = o.Id,
                    EbayOrderId = o.EbayOrderId,
                    BuyerUsername = o.BuyerUsername,
                    Title = o.Lines.Select(l => l.Title).FirstOrDefault() ?? o.EbayOrderId,
                    Total = o.Total,
                    Currency = o.Currency,
                    FulfillmentStatus = o.FulfillmentStatus,
                    StoreName = o.EbayAccount?.StoreName ?? o.EbayAccount?.Username,
                    OrderDate = o.OrderDate,
                    Quantity = o.Lines.Sum(l => l.Quantity),
                    Sku = o.Lines.Select(l => l.Sku).FirstOrDefault(s => !string.IsNullOrWhiteSpace(s))
                })
                .ToList(),
            ShopBreakdown = shopGroups,
            // Card "Quy trình xử lý đơn" (UI-11): theo PIPELINE NỘI BỘ (team tự chuyển) — không phải trạng thái sàn.
            // Key = tên enum để frontend dùng chung pipelineLabel/pipelineClass (màu cố định).
            Pipeline = Enum.GetValues<OrderPipelineStatus>()
                .Select(status => new PipelineStepDto
                {
                    Key = status.ToString(),
                    Label = status.ToString(),
                    Count = currentOrders.Count(o => o.PipelineStatus == status)
                })
                .ToList(),
            ListingActivity = listingRows.Select(l => new ListingActivityDto
            {
                Id = l.Id,
                Title = l.Product?.Title ?? l.Sku,
                Sku = l.Sku,
                Status = l.Status.ToString(),
                LastError = l.LastError,
                UpdatedAt = l.UpdatedAt
            }).ToList(),
            StaffRanking = (financeVisible ? staffIds : [])
                .Select(id => new StaffRankDto
                {
                    UserId = id,
                    Name = staffUsers.TryGetValue(id, out var u) ? u.DisplayName : "Người dùng đã xóa",
                    Listings = listingsByStaff.GetValueOrDefault(id),
                    Orders = staffOrders.TryGetValue(id, out var so) ? so.Orders : 0,
                    Revenue = staffOrders.TryGetValue(id, out var sr) ? decimal.Round(sr.Revenue, 2) : 0
                })
                .OrderByDescending(s => s.Revenue)
                .ThenByDescending(s => s.Orders)
                .ThenByDescending(s => s.Listings)
                .Take(6)
                .ToList(),
            Alerts = alerts.OrderByDescending(a => a.At).Take(12).ToList()
        };
        return Ok(dto);
    }

    private static decimal? Percent(decimal current, decimal previous)
    {
        // Kỳ trước không có dữ liệu → null để UI ẨN delta — không hiện 0%/+100% giả
        if (previous == 0)
        {
            return null;
        }

        return decimal.Round(100m * (current - previous) / previous, 1);
    }

    private IQueryable<Product> ScopedProducts(User actor) =>
        actor.Role == UserRole.SystemAdmin ? _db.Products
        : actor.TeamId is null ? _db.Products.Where(_ => false)
        : _db.Products.Where(p => p.TeamId == actor.TeamId);

    private IQueryable<Listing> ScopedListings(User actor) =>
        actor.Role == UserRole.SystemAdmin ? _db.Listings
        : actor.Role == UserRole.Employee
            ? _db.Listings.Where(l => l.EbayAccount.Assignments.Any(a => a.UserId == actor.Id))
            : actor.TeamId is null ? _db.Listings.Where(_ => false)
            : _db.Listings.Where(l => l.TeamId == actor.TeamId);

    private IQueryable<EbayOrder> ScopedOrders(User actor) =>
        actor.Role == UserRole.SystemAdmin ? _db.EbayOrders
        : actor.Role == UserRole.Employee
            ? _db.EbayOrders.Where(o => o.EbayAccount.Assignments.Any(a => a.UserId == actor.Id))
            : actor.TeamId is null ? _db.EbayOrders.Where(_ => false)
            : _db.EbayOrders.Where(o => o.TeamId == actor.TeamId);

    private IQueryable<Conversation> ScopedConversations(User actor) =>
        actor.Role == UserRole.SystemAdmin ? _db.Conversations
        : actor.Role == UserRole.Employee
            ? _db.Conversations.Where(c => c.EbayAccount.Assignments.Any(a => a.UserId == actor.Id))
            : actor.TeamId is null ? _db.Conversations.Where(_ => false)
            : _db.Conversations.Where(c => c.TeamId == actor.TeamId);

    private IQueryable<EbayAccount> ScopedStores(User actor) =>
        actor.Role == UserRole.SystemAdmin ? _db.EbayAccounts
        : actor.Role is UserRole.TeamAdmin or UserRole.Accountant && actor.TeamId is Guid teamId
            ? _db.EbayAccounts.Where(a => a.TeamId == teamId)
            : _db.EbayAccounts.Where(a => a.Assignments.Any(x => x.UserId == actor.Id));
}

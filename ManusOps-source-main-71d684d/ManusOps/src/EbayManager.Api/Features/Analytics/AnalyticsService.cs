using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Finance;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Analytics;

public class AnalyticsCardsDto
{
    public decimal Revenue { get; set; }
    public decimal NetProfit { get; set; }
    public int Orders { get; set; }
    public decimal NetReceived { get; set; }
}

public class AnalyticsDailyDto
{
    public string Date { get; set; } = string.Empty;
    public int Orders { get; set; }
    public decimal Revenue { get; set; }
    public decimal Profit { get; set; }
}

public class AnalyticsOverviewDto
{
    public int Days { get; set; }
    public List<string> Currencies { get; set; } = [];
    public bool MixedCurrencies { get; set; }
    public AnalyticsCardsDto Cards { get; set; } = new();
    public PnlCoverageDto Coverage { get; set; } = new();
    public List<AnalyticsDailyDto> Daily { get; set; } = [];
}

public class AnalyticsTopProductDto
{
    public string? ItemId { get; set; }
    public string? ImageUrl { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Sku { get; set; }
    public int Orders { get; set; }
    public decimal Revenue { get; set; }
    public decimal NetReceived { get; set; }
}

public class AnalyticsTopProductsDto
{
    public int Days { get; set; }
    public List<string> Currencies { get; set; } = [];
    public bool MixedCurrencies { get; set; }
    public List<AnalyticsTopProductDto> Items { get; set; } = [];
}

public class AnalyticsRegionDto
{
    public string? StateCode { get; set; }
    public string StateName { get; set; } = string.Empty;
    public int Orders { get; set; }
    public decimal Revenue { get; set; }
}

public class AnalyticsRegionsDto
{
    public int Days { get; set; }
    public List<string> Currencies { get; set; } = [];
    public bool MixedCurrencies { get; set; }
    public List<AnalyticsRegionDto> Items { get; set; } = [];
}

public class AnalyticsService
{
    private readonly AppDbContext _db;

    public AnalyticsService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<AnalyticsOverviewDto> OverviewAsync(User actor, int days, Guid? shopId, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var from = now.AddDays(-days);
        var accountIds = await VisibleAccountIdsAsync(actor, shopId, cancellationToken);
        var orders = await LoadOrdersAsync(accountIds, from, cancellationToken);
        var storeCharges = await _db.SettlementTransactions.AsNoTracking()
            .Where(transaction => accountIds.Contains(transaction.EbayAccountId) &&
                                  transaction.TransactionDate >= from &&
                                  transaction.MatchStatus == TransactionMatchStatus.StoreCharge)
            .Select(transaction => new { transaction.Amount, transaction.Currency, transaction.TransactionDate })
            .ToListAsync(cancellationToken);
        var cogsIndex = await FinanceOrderRules.BuildCogsIndexAsync(_db, orders, cancellationToken);
        var result = new AnalyticsOverviewDto { Days = days };

        var orderProfitById = new Dictionary<Guid, decimal>();
        foreach (var order in orders)
        {
            var cogs = FinanceOrderRules.ResolveOrderCogs(order, cogsIndex);
            if (cogs is not null)
            {
                result.Coverage.WithCogs++;
            }

            if (order.Finance?.MarketplaceFeeSource == FinanceSource.Settled)
            {
                result.Coverage.WithSettledFee++;
            }

            var revenue = order.Total;
            var netReceived = FinanceMath.NetReceived(order.Finance, order.Total);
            var profit = FinanceMath.NetProfit(order.Finance, order.Total, cogs);
            result.Cards.Revenue += revenue;
            result.Cards.NetReceived += netReceived;
            result.Cards.NetProfit += profit;
            orderProfitById[order.Id] = profit;
        }

        result.Cards.Orders = orders.Count;
        result.Cards.NetProfit += storeCharges.Sum(transaction => transaction.Amount);
        result.Coverage.Orders = orders.Count;
        result.Coverage.CogsPct = Percentage(result.Coverage.WithCogs, orders.Count);
        result.Coverage.FeePct = Percentage(result.Coverage.WithSettledFee, orders.Count);
        result.Currencies = orders.Select(order => order.Currency)
            .Concat(storeCharges.Select(transaction => transaction.Currency))
            .Where(currency => !string.IsNullOrWhiteSpace(currency))
            .Select(currency => currency.ToUpperInvariant())
            .Distinct()
            .OrderBy(currency => currency)
            .ToList();
        result.MixedCurrencies = result.Currencies.Count > 1;

        var firstDay = now.AddDays(-(days - 1)).UtcDateTime.Date;
        result.Daily = Enumerable.Range(0, days)
            .Select(offset => firstDay.AddDays(offset))
            .Select(day =>
            {
                var dayOrders = orders.Where(order => order.OrderDate.UtcDateTime.Date == day).ToList();
                return new AnalyticsDailyDto
                {
                    Date = day.ToString("yyyy-MM-dd"),
                    Orders = dayOrders.Count,
                    Revenue = dayOrders.Sum(order => order.Total),
                    Profit = dayOrders.Sum(order => orderProfitById[order.Id]) + storeCharges
                        .Where(transaction => transaction.TransactionDate.UtcDateTime.Date == day)
                        .Sum(transaction => transaction.Amount)
                };
            })
            .ToList();
        return result;
    }

    public async Task<AnalyticsTopProductsDto> TopProductsAsync(User actor, int days, Guid? shopId, CancellationToken cancellationToken)
    {
        var from = DateTimeOffset.UtcNow.AddDays(-days);
        var accountIds = await VisibleAccountIdsAsync(actor, shopId, cancellationToken);
        var orders = await LoadOrdersAsync(accountIds, from, cancellationToken);
        var groups = new Dictionary<string, ProductAccumulator>(StringComparer.OrdinalIgnoreCase);

        foreach (var order in orders.OrderByDescending(order => order.OrderDate))
        {
            var lines = order.Lines.ToList();
            if (lines.Count == 0)
            {
                continue;
            }

            var weights = lines.Select(line => Math.Max(0m, line.Price * line.Quantity)).ToList();
            var revenueShares = Allocate(order.Total, weights);
            var netShares = Allocate(FinanceMath.NetReceived(order.Finance, order.Total), weights);
            for (var index = 0; index < lines.Count; index++)
            {
                var line = lines[index];
                var key = ProductKey(line);
                if (!groups.TryGetValue(key, out var group))
                {
                    group = new ProductAccumulator(line);
                    groups[key] = group;
                }

                group.Absorb(line);
                group.OrderIds.Add(order.Id);
                group.Revenue += revenueShares[index];
                group.NetReceived += netShares[index];
            }
        }

        var currencies = CurrencyList(orders);
        return new AnalyticsTopProductsDto
        {
            Days = days,
            Currencies = currencies,
            MixedCurrencies = currencies.Count > 1,
            Items = groups.Values
                .OrderByDescending(group => group.Revenue)
                .ThenBy(group => group.Title)
                .Select(group => new AnalyticsTopProductDto
                {
                    ItemId = group.ItemId,
                    ImageUrl = group.ImageUrl,
                    Title = group.Title,
                    Sku = group.Sku,
                    Orders = group.OrderIds.Count,
                    Revenue = group.Revenue,
                    NetReceived = group.NetReceived
                })
                .ToList()
        };
    }

    public async Task<AnalyticsRegionsDto> RegionsAsync(User actor, int days, Guid? shopId, CancellationToken cancellationToken)
    {
        var from = DateTimeOffset.UtcNow.AddDays(-days);
        var accountIds = await VisibleAccountIdsAsync(actor, shopId, cancellationToken);
        var orders = await LoadOrdersAsync(accountIds, from, cancellationToken);
        var items = orders
            .GroupBy(order => UsZipStateLookup.Resolve(order.ShipToPostalCode))
            .Select(group => new AnalyticsRegionDto
            {
                StateCode = group.Key?.Code,
                StateName = group.Key?.Name ?? "Không xác định",
                Orders = group.Count(),
                Revenue = group.Sum(order => order.Total)
            })
            .OrderByDescending(region => region.Revenue)
            .ThenBy(region => region.StateName)
            .ToList();
        var currencies = CurrencyList(orders);
        return new AnalyticsRegionsDto
        {
            Days = days,
            Currencies = currencies,
            MixedCurrencies = currencies.Count > 1,
            Items = items
        };
    }

    private async Task<List<EbayOrder>> LoadOrdersAsync(List<Guid> accountIds, DateTimeOffset from, CancellationToken cancellationToken) =>
        await _db.EbayOrders.AsNoTracking()
            .Include(order => order.Finance)
            .Include(order => order.Lines)
            .Where(order => accountIds.Contains(order.EbayAccountId) && order.OrderDate >= from)
            .Where(FinanceOrderRules.IncludedInReports)
            .ToListAsync(cancellationToken);

    private async Task<List<Guid>> VisibleAccountIdsAsync(User actor, Guid? shopId, CancellationToken cancellationToken)
    {
        AccessRules.EnsureFinanceAccess(actor);
        var visible = _db.EbayAccounts.AsNoTracking().AsQueryable();
        if (actor.Role != UserRole.SystemAdmin)
        {
            visible = actor.TeamId is null ? visible.Where(_ => false) : visible.Where(account => account.TeamId == actor.TeamId);
        }

        if (shopId is Guid requestedShop)
        {
            if (!await visible.AnyAsync(account => account.Id == requestedShop, cancellationToken))
            {
                throw new AppException(403, "Bạn không có quyền xem cửa hàng này.", "forbidden");
            }

            return [requestedShop];
        }

        return await visible.Select(account => account.Id).ToListAsync(cancellationToken);
    }

    private static List<decimal> Allocate(decimal total, IReadOnlyList<decimal> weights)
    {
        var allocations = new List<decimal>(weights.Count);
        var weightTotal = weights.Sum();
        decimal allocated = 0m;
        for (var index = 0; index < weights.Count; index++)
        {
            var value = index == weights.Count - 1
                ? total - allocated
                : weightTotal == 0m ? total / weights.Count : total * weights[index] / weightTotal;
            allocations.Add(value);
            allocated += value;
        }

        return allocations;
    }

    private static string ProductKey(EbayOrderLine line)
    {
        if (!string.IsNullOrWhiteSpace(line.ItemId)) return $"item:{line.ItemId.Trim()}";
        if (!string.IsNullOrWhiteSpace(line.Sku)) return $"sku:{line.Sku.Trim()}";
        return $"line:{line.LineItemId}";
    }

    private static List<string> CurrencyList(IEnumerable<EbayOrder> orders) => orders
        .Select(order => order.Currency)
        .Where(currency => !string.IsNullOrWhiteSpace(currency))
        .Select(currency => currency.ToUpperInvariant())
        .Distinct()
        .OrderBy(currency => currency)
        .ToList();

    private static int Percentage(int part, int total) => total == 0 ? 0 : (int)Math.Round(part * 100.0 / total);

    private sealed class ProductAccumulator
    {
        public ProductAccumulator(EbayOrderLine line)
        {
            ItemId = string.IsNullOrWhiteSpace(line.ItemId) ? null : line.ItemId;
            ImageUrl = line.ImageUrl;
            Title = line.Title;
            Sku = line.Sku;
        }

        public string? ItemId { get; }
        public string? ImageUrl { get; private set; }
        public string Title { get; }
        public string? Sku { get; private set; }
        public HashSet<Guid> OrderIds { get; } = [];

        /// <summary>
        /// Đơn duyệt từ mới về cũ nên tiêu đề lấy theo đơn mới nhất; nhưng ảnh/SKU chỉ có ở một số dòng
        /// (ảnh lấp dần sau sync) — thiếu thì mượn của dòng cũ hơn thay vì để trống cả nhóm.
        /// </summary>
        public void Absorb(EbayOrderLine line)
        {
            ImageUrl ??= string.IsNullOrWhiteSpace(line.ImageUrl) ? null : line.ImageUrl;
            Sku ??= string.IsNullOrWhiteSpace(line.Sku) ? null : line.Sku;
        }
        public decimal Revenue { get; set; }
        public decimal NetReceived { get; set; }
    }
}

using System.Linq.Expressions;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Finance;

/// <summary>Quy tắc đơn và giá vốn dùng chung cho các báo cáo tài chính.</summary>
public static class FinanceOrderRules
{
    public static readonly Expression<Func<EbayOrder, bool>> IncludedInReports = order =>
        order.PipelineStatus != OrderPipelineStatus.Cancelled &&
        order.PaymentStatus != "FULLY_REFUNDED";

    public static async Task<Dictionary<(Guid TeamId, string Sku), (Product Product, List<CogsEntry> Entries)>> BuildCogsIndexAsync(
        AppDbContext db,
        List<EbayOrder> orders,
        CancellationToken cancellationToken)
    {
        var skus = orders.SelectMany(order => order.Lines)
            .Where(line => !string.IsNullOrWhiteSpace(line.Sku))
            .Select(line => line.Sku!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var teamIds = orders.Select(order => order.TeamId).Distinct().ToList();
        var products = await db.Products.AsNoTracking()
            .Where(product => teamIds.Contains(product.TeamId) && skus.Contains(product.Sku))
            .ToListAsync(cancellationToken);
        var productIds = products.Select(product => product.Id).ToList();
        var entries = await db.CogsEntries.AsNoTracking()
            .Where(entry => productIds.Contains(entry.ProductId))
            .ToListAsync(cancellationToken);
        var entriesByProduct = entries.GroupBy(entry => entry.ProductId)
            .ToDictionary(group => group.Key, group => group.ToList());

        var index = new Dictionary<(Guid, string), (Product, List<CogsEntry>)>();
        foreach (var product in products)
        {
            index[(product.TeamId, product.Sku)] = (product, entriesByProduct.GetValueOrDefault(product.Id, []));
        }

        return index;
    }

    /// <summary>
    /// Ưu tiên chi phí thực tế; nếu chưa có thì cộng COGS có hiệu lực của từng dòng.
    /// Thiếu một dòng sẽ trả null để giao diện báo đúng độ phủ thay vì đoán một phần.
    /// </summary>
    public static decimal? ResolveOrderCogs(
        EbayOrder order,
        Dictionary<(Guid TeamId, string Sku), (Product Product, List<CogsEntry> Entries)> cogsIndex)
    {
        if (order.Finance?.ProductionCost is decimal actual && order.Finance.ProductionCostSource != ProductionCostSource.None)
        {
            return actual;
        }

        if (order.Lines.Count == 0)
        {
            return null;
        }

        decimal total = 0m;
        foreach (var line in order.Lines)
        {
            if (string.IsNullOrWhiteSpace(line.Sku) || !cogsIndex.TryGetValue((order.TeamId, line.Sku), out var hit))
            {
                return null;
            }

            var effective = CogsService.ResolveEffective(hit.Entries, order.OrderDate);
            var unit = effective ?? (hit.Product.CostPrice > 0 ? hit.Product.CostPrice : (decimal?)null);
            if (unit is null)
            {
                return null;
            }

            total += unit.Value * line.Quantity;
        }

        return total;
    }
}

using EbayManager.Api.Entities;

namespace EbayManager.Api.Features.Finance;

/// <summary>Số chỉ dành cho màn đơn; null khi thiếu nguồn, không thay số báo cáo.</summary>
public sealed record OrderDisplayMoney(
    decimal TotalSellerReceives,
    decimal BuyerPaid,
    decimal? Tax,
    decimal? SellingFee,
    decimal? AdFee,
    FinanceSource FeeSource,
    decimal? ShippingCostMarketplace,
    decimal? Net,
    FinanceSource NetSource,
    decimal? RefundBySeller,
    decimal? ProductionCost,
    ProductionCostSource ProductionCostSource,
    decimal? Profit,
    decimal? Margin);

/// <summary>
/// Công thức tài chính CHUẨN HÓA MỘT CHỖ (docs/SPEC-TINH-NANG.md mục 5).
/// Mọi màn hình (P&L, settlement, order detail) phải dùng chung các hàm này —
/// không màn nào tự chế công thức riêng.
/// </summary>
public static class FinanceMath
{
    /// <summary>Tổng người bán nhận = tiền hàng + phí ship khách trả − giảm giá (thuế sàn thu KHÔNG cộng).</summary>
    public static decimal TotalSellerReceives(OrderFinance? finance, decimal orderTotal)
    {
        if (finance?.ItemSubtotal is decimal subtotal)
        {
            return subtotal + (finance.ShippingPaidByBuyer ?? 0m) - (finance.Discount ?? 0m);
        }

        // Fallback khi sàn không trả pricingSummary: tổng đơn trừ thuế đã thu hộ
        return orderTotal - (finance?.TaxCollected ?? 0m);
    }

    /// <summary>Phí sàn ĐÃ ĐỐI CHIẾU (source Settled). Chưa đối chiếu → null, không đoán.</summary>
    public static decimal? SettledMarketplaceFee(OrderFinance? finance) =>
        finance?.MarketplaceFeeSource == FinanceSource.Settled ? finance.MarketplaceFee : null;

    /// <summary>Thực nhận = người mua đã trả − phí sàn − phí ship sàn (nếu có). Thiếu thành phần nào tính 0 — độ phủ phải đi kèm.</summary>
    public static decimal NetReceived(OrderFinance? finance, decimal orderTotal)
    {
        // Fallback khi sàn chưa trả totalReceived: dùng đúng định nghĩa "người bán nhận" (không cộng thuế sàn thu hộ),
        // thay vì tổng đơn đã gồm thuế — trước đây lợi nhuận bị tính dư phần thuế eBay nộp hộ.
        var received = finance?.TotalReceived ?? TotalSellerReceives(finance, orderTotal);
        var fee = SettledMarketplaceFee(finance) ?? 0m;
        var shipMarketplace = finance?.ShippingCostSource is FinanceSource.Settled or FinanceSource.Estimated
            ? finance!.ShippingCostMarketplace ?? 0m
            : 0m;
        return received - fee - shipMarketplace;
    }

    /// <summary>Lợi nhuận ròng = thực nhận − chi phí sản xuất (COGS/thực tế) − chi phí ship mình chịu.</summary>
    public static decimal NetProfit(OrderFinance? finance, decimal orderTotal, decimal? productionCost) =>
        NetReceived(finance, orderTotal) - (productionCost ?? 0m);

    /// <summary>Biên % = lợi nhuận ròng / tổng người bán nhận (null khi mẫu số 0).</summary>
    public static decimal? Margin(decimal netProfit, decimal totalSellerReceives) =>
        totalSellerReceives == 0m ? null : Math.Round(netProfit / totalSellerReceives * 100m, 1);

    /// <summary>
    /// Số hiển thị ở Đơn hàng: dùng phí đã đối chiếu, nếu chưa có thì phí eBay báo tạm.
    /// Khác NetReceived/NetProfit báo cáo: thiếu phí hoặc chi phí sản xuất thì trả null, không ngầm tính 0.
    /// </summary>
    public static OrderDisplayMoney ForOrderDisplay(
        OrderFinance? finance, decimal orderTotal, decimal? adFee, decimal? refundBySeller)
    {
        var sellerReceives = TotalSellerReceives(finance, orderTotal);
        var feeSource = finance?.MarketplaceFee is not null &&
            finance.MarketplaceFeeSource is FinanceSource.Settled or FinanceSource.Estimated
                ? finance.MarketplaceFeeSource : FinanceSource.None;
        var fee = feeSource == FinanceSource.None ? null : finance!.MarketplaceFee;
        var sellingFee = fee is null ? null : fee - (adFee ?? 0m);
        var shippingCost = finance?.ShippingCostSource is FinanceSource.Settled or FinanceSource.Estimated
            ? finance.ShippingCostMarketplace : null;
        decimal? net = fee is null ? null : sellerReceives - fee.Value - (shippingCost ?? 0m) - (refundBySeller ?? 0m);
        var productionCost = finance?.ProductionCost;
        var profit = net is null || productionCost is null ? null : net - productionCost;
        return new OrderDisplayMoney(
            sellerReceives, orderTotal, finance?.TaxCollected, sellingFee, adFee, feeSource,
            shippingCost, net, feeSource, refundBySeller, productionCost,
            finance?.ProductionCostSource ?? ProductionCostSource.None,
            profit, profit is null ? null : Margin(profit.Value, sellerReceives));
    }
}

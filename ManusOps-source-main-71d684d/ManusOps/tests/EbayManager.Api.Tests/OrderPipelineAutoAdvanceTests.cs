using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Orders;
using EbayManager.Api.Integrations.Ebay;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

/// <summary>
/// L15 (2026-09-04): đội Fulfillment gửi hàng trên Seller Hub thì lượt đồng bộ sau phải tự chuyển quy trình nội bộ
/// sang Shipped (và Cancelled khi eBay hủy), ghi lịch sử actor = hệ thống; không hạ cấp, không đụng đơn đã Completed.
/// </summary>
public class OrderPipelineAutoAdvanceTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public OrderPipelineAutoAdvanceTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    private static RemoteOrder Order(string id, string fulfillment, string? cancel = null) => new()
    {
        OrderId = id, BuyerUsername = "b", Total = 10m, Currency = "USD", PaymentStatus = "PAID",
        FulfillmentStatus = fulfillment, CancelState = cancel,
        CreationDate = DateTimeOffset.UtcNow.AddDays(-3), LastModified = DateTimeOffset.UtcNow,
        Lines = [new RemoteOrderLine { LineItemId = $"{id}-1", Title = "x", Quantity = 1, Price = 10m }]
    };

    private async Task SyncAsync(Guid accountId, params RemoteOrder[] orders)
    {
        _factory.FakeSell.AddOrders(orders);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var account = await db.EbayAccounts.FirstAsync(a => a.Id == accountId);
        await scope.ServiceProvider.GetRequiredService<OrderService>().SyncAccountAsync(account, CancellationToken.None, fullBackfill: true);
    }

    [Fact]
    public async Task Order_shipped_on_ebay_after_first_sync_moves_from_unprocessed_to_shipped_with_system_audit()
    {
        var (_, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        await SyncAsync(accountId, Order("adv-1", "NOT_STARTED"));
        using (var check = _factory.Services.CreateScope())
        {
            var db = check.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(OrderPipelineStatus.Unprocessed, (await db.EbayOrders.SingleAsync(o => o.EbayOrderId == "adv-1")).PipelineStatus);
        }

        // Fulfillment gửi hàng trên Seller Hub → eBay báo FULFILLED ở lượt sau.
        await SyncAsync(accountId, Order("adv-1", "FULFILLED"));
        using var verify = _factory.Services.CreateScope();
        var vdb = verify.ServiceProvider.GetRequiredService<AppDbContext>();
        var order = await vdb.EbayOrders.SingleAsync(o => o.EbayOrderId == "adv-1");
        Assert.Equal(OrderPipelineStatus.Shipped, order.PipelineStatus);
        var audit = await vdb.AuditLogs.Where(a => a.EntityId == order.Id.ToString() && a.Action == "order.pipeline").ToListAsync();
        Assert.Contains(audit, a => a.ActorUserId == null && (a.MetadataJson ?? "").Contains("\"by\":\"sync\""));
    }

    [Fact]
    public async Task Cancelled_on_ebay_moves_open_order_to_cancelled_but_completed_order_is_left_alone()
    {
        var (_, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        await SyncAsync(accountId, Order("adv-2", "NOT_STARTED"), Order("adv-3", "NOT_STARTED"));
        using (var seed = _factory.Services.CreateScope())
        {
            var db = seed.ServiceProvider.GetRequiredService<AppDbContext>();
            var done = await db.EbayOrders.SingleAsync(o => o.EbayOrderId == "adv-3");
            done.PipelineStatus = OrderPipelineStatus.Completed; // đội đã đóng tay
            await db.SaveChangesAsync();
        }

        await SyncAsync(accountId, Order("adv-2", "NOT_STARTED", "CANCELED"), Order("adv-3", "FULFILLED", "CANCELED"));
        using var verify = _factory.Services.CreateScope();
        var vdb = verify.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(OrderPipelineStatus.Cancelled, (await vdb.EbayOrders.SingleAsync(o => o.EbayOrderId == "adv-2")).PipelineStatus);
        Assert.Equal(OrderPipelineStatus.Completed, (await vdb.EbayOrders.SingleAsync(o => o.EbayOrderId == "adv-3")).PipelineStatus);
    }
}

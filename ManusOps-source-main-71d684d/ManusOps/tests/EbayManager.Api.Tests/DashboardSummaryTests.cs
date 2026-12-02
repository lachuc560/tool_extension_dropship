using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

public class DashboardSummaryTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public DashboardSummaryTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    private static EbayOrder MakeOrder(Guid teamId, Guid accountId, string id, decimal total, DateTimeOffset orderDate, string sku)
    {
        var order = new EbayOrder
        {
            Id = Guid.NewGuid(),
            TeamId = teamId,
            EbayAccountId = accountId,
            EbayOrderId = id,
            BuyerUsername = "buyer",
            Total = total,
            Currency = "USD",
            PaymentStatus = "PAID",
            FulfillmentStatus = "FULFILLED",
            OrderDate = orderDate,
            SyncedAt = DateTimeOffset.UtcNow
        };
        order.Lines.Add(new EbayOrderLine
        {
            Id = Guid.NewGuid(),
            OrderId = order.Id,
            LineItemId = $"{id}-l1",
            Sku = sku,
            Title = "Widget",
            Quantity = 1,
            Price = total
        });
        return order;
    }

    [Fact]
    public async Task Summary_returns_real_deltas_previous_period_and_full_daily_series_with_profit()
    {
        var (client, teamId, productId, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var now = DateTimeOffset.UtcNow;
        string sku;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            // Giá vốn 10 cho SKU của product seed → profit = revenue − 10/line
            var product = await db.Products.FirstAsync(p => p.Id == productId);
            product.CostPrice = 10m;
            sku = product.Sku;
            db.EbayOrders.AddRange(
                MakeOrder(teamId, accountId, "dash-cur-1", 100m, now.AddDays(-1), sku),
                MakeOrder(teamId, accountId, "dash-cur-2", 60m, now.AddDays(-2), sku),
                MakeOrder(teamId, accountId, "dash-prev-1", 80m, now.AddDays(-10), sku));
            await db.SaveChangesAsync();
        }

        var dto = await client.GetFromJsonAsync<JsonElement>($"/api/dashboard/summary?days=7&shopId={accountId}");

        // Kỳ này: 2 đơn / $160; kỳ trước: 1 đơn / $80 → delta thật
        Assert.Equal(2, dto.GetProperty("newOrders").GetInt32());
        Assert.Equal(160m, dto.GetProperty("revenue30Days").GetDecimal());
        Assert.Equal(1, dto.GetProperty("previousOrders").GetInt32());
        Assert.Equal(80m, dto.GetProperty("previousRevenue").GetDecimal());
        Assert.Equal(100m, dto.GetProperty("ordersChangePct").GetDecimal());   // (2-1)/1
        Assert.Equal(100m, dto.GetProperty("revenueChangePct").GetDecimal());  // (160-80)/80
        // Lợi nhuận kỳ trước THẬT: 80 − 10 = 70; kỳ này 160 − 20 = 140 → +100%
        Assert.Equal(70m, dto.GetProperty("previousProfit").GetDecimal());
        Assert.Equal(140m, dto.GetProperty("netProfit").GetDecimal());
        Assert.Equal(100m, dto.GetProperty("profitChangePct").GetDecimal());

        // Chuỗi theo ngày: đủ 7 điểm, có profit, tổng khớp headline
        var trend = dto.GetProperty("orderTrend").EnumerateArray().ToList();
        Assert.Equal(7, trend.Count);
        Assert.Equal(160m, trend.Sum(p => p.GetProperty("revenue").GetDecimal()));
        Assert.Equal(140m, trend.Sum(p => p.GetProperty("profit").GetDecimal()));
        Assert.Equal(2, trend.Sum(p => p.GetProperty("orders").GetInt32()));
    }

    [Fact]
    public async Task Summary_hides_deltas_when_previous_period_is_empty()
    {
        var (client, teamId, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var now = DateTimeOffset.UtcNow;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.EbayOrders.Add(MakeOrder(teamId, accountId, "dash-only-cur", 50m, now.AddDays(-1), "no-such-sku"));
            await db.SaveChangesAsync();
        }

        var dto = await client.GetFromJsonAsync<JsonElement>($"/api/dashboard/summary?days=7&shopId={accountId}");

        // Kỳ trước trống → null hết, KHÔNG trả 0%/+100% giả
        Assert.Equal(JsonValueKind.Null, dto.GetProperty("ordersChangePct").ValueKind);
        Assert.Equal(JsonValueKind.Null, dto.GetProperty("revenueChangePct").ValueKind);
        Assert.Equal(JsonValueKind.Null, dto.GetProperty("profitChangePct").ValueKind);
        Assert.Equal(JsonValueKind.Null, dto.GetProperty("previousOrders").ValueKind);
        Assert.Equal(JsonValueKind.Null, dto.GetProperty("previousRevenue").ValueKind);
        // SKU không có giá vốn → thiếu 1 dòng, profit = revenue (giá vốn đã biết = 0)
        Assert.Equal(1, dto.GetProperty("missingCogsLines").GetInt32());
        Assert.Equal(50m, dto.GetProperty("netProfit").GetDecimal());
    }

    [Fact]
    public async Task Summary_pipeline_counts_internal_status_and_staff_ranking_uses_real_orders()
    {
        var (client, teamId, productId, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var now = DateTimeOffset.UtcNow;
        Guid staffId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var staffUser = new User
            {
                Id = Guid.NewGuid(),
                TeamId = teamId,
                Email = $"rank-{Guid.NewGuid():N}@example.com",
                DisplayName = "NV Xuất Sắc",
                Role = UserRole.Employee,
                IsActive = true,
                PasswordHash = "x"
            };
            db.Users.Add(staffUser);
            staffId = staffUser.Id;

            var shipped = MakeOrder(teamId, accountId, "pl-shipped", 100m, now.AddDays(-1), "no-sku-1");
            shipped.PipelineStatus = OrderPipelineStatus.Shipped;
            shipped.AssigneeUserId = staffUser.Id;
            var unprocessed = MakeOrder(teamId, accountId, "pl-unprocessed", 60m, now.AddDays(-2), "no-sku-2");
            unprocessed.AssigneeUserId = staffUser.Id; // mặc định PipelineStatus = Unprocessed
            var completedNoAssignee = MakeOrder(teamId, accountId, "pl-completed", 40m, now.AddDays(-3), "no-sku-3");
            completedNoAssignee.PipelineStatus = OrderPipelineStatus.Completed;
            db.EbayOrders.AddRange(shipped, unprocessed, completedNoAssignee);
            // Người làm listing của hai đơn đầu (nối theo SKU dòng đơn); đơn thứ ba không có listing trong app.
            foreach (var sku in new[] { "no-sku-1", "no-sku-2" })
            {
                db.Listings.Add(new Listing
                {
                    Id = Guid.NewGuid(), TeamId = teamId, ProductId = productId, EbayAccountId = accountId,
                    CreatedByUserId = staffUser.Id, Sku = sku, Price = 10m, CorrelationId = Guid.NewGuid().ToString("N")
                });
            }
            await db.SaveChangesAsync();
        }

        var dto = await client.GetFromJsonAsync<JsonElement>($"/api/dashboard/summary?days=7&shopId={accountId}");

        // Pipeline đếm theo trạng thái NỘI BỘ (key = tên enum), không phải FulfillmentStatus sàn
        var pipeline = dto.GetProperty("pipeline").EnumerateArray()
            .ToDictionary(p => p.GetProperty("key").GetString()!, p => p.GetProperty("count").GetInt32());
        Assert.Equal(1, pipeline["Shipped"]);
        Assert.Equal(1, pipeline["Unprocessed"]);
        Assert.Equal(1, pipeline["Completed"]);
        Assert.Equal(0, pipeline["Failed"]);
        Assert.Equal(3, pipeline.Values.Sum());

        // Ranking: listing, đơn, doanh thu thật theo người làm listing — không còn 0 giả, không theo người phụ trách
        var top = dto.GetProperty("staffRanking").EnumerateArray().First();
        Assert.Equal(staffId, top.GetProperty("userId").GetGuid());
        Assert.Equal(2, top.GetProperty("listings").GetInt32());
        Assert.Equal(2, top.GetProperty("orders").GetInt32());
        Assert.Equal(160m, top.GetProperty("revenue").GetDecimal());
    }
}

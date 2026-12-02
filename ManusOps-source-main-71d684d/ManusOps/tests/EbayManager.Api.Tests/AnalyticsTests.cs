using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

public class AnalyticsTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public AnalyticsTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Overview_normalizes_days_and_matches_pnl_after_excluding_cancelled_and_fully_refunded_orders()
    {
        var (client, teamId, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var now = DateTimeOffset.UtcNow;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.EbayOrders.AddRange(
                Order(teamId, accountId, "analytics-valid", now.AddDays(-2), 100m, 15m, 20m),
                Order(teamId, accountId, "analytics-valid-20d", now.AddDays(-20), 50m, 5m, 10m),
                Order(teamId, accountId, "analytics-cancelled", now.AddDays(-1), 200m, 20m, 30m,
                    pipeline: OrderPipelineStatus.Cancelled),
                Order(teamId, accountId, "analytics-refunded", now.AddDays(-1), 300m, 30m, 40m,
                    paymentStatus: "FULLY_REFUNDED"));
            db.SettlementTransactions.Add(new SettlementTransaction
            {
                Id = Guid.NewGuid(),
                TeamId = teamId,
                EbayAccountId = accountId,
                ExternalTransactionId = $"analytics-store-{Guid.NewGuid():N}",
                TransactionType = "NON_SALE_CHARGE",
                Amount = -5m,
                Currency = "USD",
                TransactionDate = now.AddDays(-1),
                MatchStatus = TransactionMatchStatus.StoreCharge
            });
            await db.SaveChangesAsync();
        }

        var analytics = await client.GetFromJsonAsync<JsonElement>($"/api/analytics/overview?days=8&shopId={accountId}");
        var pnl = await client.GetFromJsonAsync<JsonElement>($"/api/finance/pnl?days=30&groupBy=shop&shopId={accountId}");
        var cards = analytics.GetProperty("cards");
        var pnlTotals = pnl.GetProperty("totals");

        Assert.Equal(30, analytics.GetProperty("days").GetInt32());
        Assert.Equal(2, cards.GetProperty("orders").GetInt32());
        Assert.Equal(150m, cards.GetProperty("revenue").GetDecimal());
        Assert.Equal(130m, cards.GetProperty("netReceived").GetDecimal());
        Assert.Equal(95m, cards.GetProperty("netProfit").GetDecimal());
        Assert.Equal(pnlTotals.GetProperty("revenue").GetDecimal(), cards.GetProperty("revenue").GetDecimal());
        Assert.Equal(pnlTotals.GetProperty("netProfit").GetDecimal(), cards.GetProperty("netProfit").GetDecimal());
        Assert.Equal(30, analytics.GetProperty("daily").GetArrayLength());
        var storeChargeDay = analytics.GetProperty("daily").EnumerateArray()
            .Single(day => day.GetProperty("date").GetString() == now.AddDays(-1).ToString("yyyy-MM-dd"));
        Assert.Equal(-5m, storeChargeDay.GetProperty("profit").GetDecimal());
        Assert.Equal(cards.GetProperty("revenue").GetDecimal(),
            analytics.GetProperty("daily").EnumerateArray().Sum(day => day.GetProperty("revenue").GetDecimal()));
        Assert.Equal(cards.GetProperty("netProfit").GetDecimal(),
            analytics.GetProperty("daily").EnumerateArray().Sum(day => day.GetProperty("profit").GetDecimal()));
    }

    [Fact]
    public async Task Top_products_allocates_order_totals_by_line_value_and_splits_evenly_when_total_is_zero()
    {
        var (client, teamId, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var now = DateTimeOffset.UtcNow;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var weighted = Order(teamId, accountId, "analytics-weighted", now.AddDays(-1), 120m, 20m, 0m);
            weighted.Lines =
            [
                Line(weighted.Id, "item-a", "SKU-A", "Sản phẩm A", 1, 30m, "https://example.com/a.jpg"),
                Line(weighted.Id, "item-b", "SKU-B", "Sản phẩm B", 1, 70m, "https://example.com/b.jpg")
            ];
            var zero = Order(teamId, accountId, "analytics-zero", now.AddHours(-4), 10m, 0m, 0m);
            zero.Lines =
            [
                Line(zero.Id, "item-c", "SKU-C", "Sản phẩm C", 1, 0m, null),
                Line(zero.Id, "item-d", "SKU-D", "Sản phẩm D", 2, 0m, null)
            ];
            // Đơn mới nhất của item-a chưa có ảnh (Browse API lấp dần) → nhóm vẫn phải lấy ảnh từ đơn cũ hơn
            var newest = Order(teamId, accountId, "analytics-newest", now.AddHours(-1), 30m, 0m, 0m);
            newest.Lines = [Line(newest.Id, "item-a", "SKU-A", "Sản phẩm A", 1, 30m, null)];
            db.EbayOrders.AddRange(weighted, zero, newest);
            await db.SaveChangesAsync();
        }

        var result = await client.GetFromJsonAsync<JsonElement>($"/api/analytics/top-products?days=7&shopId={accountId}");
        var items = result.GetProperty("items").EnumerateArray()
            .ToDictionary(item => item.GetProperty("itemId").GetString()!);

        Assert.Equal(66m, items["item-a"].GetProperty("revenue").GetDecimal());
        Assert.Equal(60m, items["item-a"].GetProperty("netReceived").GetDecimal());
        Assert.Equal(2, items["item-a"].GetProperty("orders").GetInt32());
        Assert.Equal("https://example.com/a.jpg", items["item-a"].GetProperty("imageUrl").GetString());
        Assert.Equal(84m, items["item-b"].GetProperty("revenue").GetDecimal());
        Assert.Equal(70m, items["item-b"].GetProperty("netReceived").GetDecimal());
        Assert.Equal(5m, items["item-c"].GetProperty("revenue").GetDecimal());
        Assert.Equal(5m, items["item-d"].GetProperty("revenue").GetDecimal());
        Assert.Equal(160m, items.Values.Sum(item => item.GetProperty("revenue").GetDecimal()));
        Assert.Equal(140m, items.Values.Sum(item => item.GetProperty("netReceived").GetDecimal()));
    }

    [Fact]
    public async Task Regions_normalizes_zip_plus_four_before_mapping_the_three_digit_prefix()
    {
        var (client, teamId, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var minnesota = Order(teamId, accountId, "analytics-region", DateTimeOffset.UtcNow.AddDays(-1), 75m, 5m, 10m);
            minnesota.ShipToPostalCode = "55330-6241";
            var unknown = Order(teamId, accountId, "analytics-region-unknown", DateTimeOffset.UtcNow.AddHours(-8), 25m, 0m, 0m);
            unknown.ShipToPostalCode = "không rõ";
            var capital = Order(teamId, accountId, "analytics-region-dc", DateTimeOffset.UtcNow.AddHours(-6), 40m, 0m, 0m);
            capital.ShipToPostalCode = "20500";
            db.EbayOrders.AddRange(minnesota, unknown, capital);
            await db.SaveChangesAsync();
        }

        var result = await client.GetFromJsonAsync<JsonElement>($"/api/analytics/regions?days=7&shopId={accountId}");
        var rows = result.GetProperty("items").EnumerateArray().ToList();
        var state = rows.Single(row => row.GetProperty("stateCode").GetString() == "MN");
        Assert.Equal("Minnesota", state.GetProperty("stateName").GetString());
        Assert.Equal(1, state.GetProperty("orders").GetInt32());
        Assert.Equal(75m, state.GetProperty("revenue").GetDecimal());

        var unmapped = rows.Single(row => row.GetProperty("stateCode").ValueKind == JsonValueKind.Null);
        Assert.Equal("Không xác định", unmapped.GetProperty("stateName").GetString());
        Assert.Equal(25m, unmapped.GetProperty("revenue").GetDecimal());

        var districtOfColumbia = rows.Single(row => row.GetProperty("stateCode").GetString() == "DC");
        Assert.Equal("Washington, D.C.", districtOfColumbia.GetProperty("stateName").GetString());
        Assert.Equal(40m, districtOfColumbia.GetProperty("revenue").GetDecimal());
    }

    [Fact]
    public async Task Analytics_endpoints_return_forbidden_for_a_shop_outside_the_actor_scope()
    {
        var (_, ownTeamId, _, _) = await TestAuth.SeedListingContextAsync(_factory);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        const string password = "AnalyticsAdmin123!";
        Guid foreignAccountId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
            var actor = new User
            {
                Id = Guid.NewGuid(),
                TeamId = ownTeamId,
                Email = $"analytics-{suffix}@test.local",
                DisplayName = "Quản trị Analytics",
                Role = UserRole.TeamAdmin,
                IsActive = true
            };
            actor.PasswordHash = hasher.HashPassword(actor, password);
            var foreignTeam = new Team { Id = Guid.NewGuid(), Name = $"Foreign {suffix}" };
            var foreignAccount = new EbayAccount
            {
                Id = Guid.NewGuid(),
                TeamId = foreignTeam.Id,
                EbayUserId = $"foreign-{suffix}",
                StoreName = "Cửa hàng ngoài quyền",
                EncryptedAccessToken = "test",
                EncryptedRefreshToken = "test",
                AccessTokenExpiresAt = DateTimeOffset.UtcNow.AddHours(1)
            };
            db.AddRange(actor, foreignTeam, foreignAccount);
            await db.SaveChangesAsync();
            foreignAccountId = foreignAccount.Id;
        }

        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", await TestAuth.LoginAsync(client, $"analytics-{suffix}@test.local", password));

        foreach (var endpoint in new[] { "overview", "top-products", "regions" })
        {
            var response = await client.GetAsync($"/api/analytics/{endpoint}?shopId={foreignAccountId}");
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }
    }

    private static EbayOrder Order(
        Guid teamId,
        Guid accountId,
        string externalId,
        DateTimeOffset date,
        decimal total,
        decimal marketplaceFee,
        decimal productionCost,
        OrderPipelineStatus pipeline = OrderPipelineStatus.Unprocessed,
        string paymentStatus = "PAID")
    {
        var id = Guid.NewGuid();
        return new EbayOrder
        {
            Id = id,
            TeamId = teamId,
            EbayAccountId = accountId,
            EbayOrderId = $"{externalId}-{Guid.NewGuid():N}",
            Total = total,
            Currency = "USD",
            PaymentStatus = paymentStatus,
            FulfillmentStatus = "NOT_STARTED",
            OrderDate = date,
            PipelineStatus = pipeline,
            ShipToPostalCode = "10001",
            Finance = new OrderFinance
            {
                Id = Guid.NewGuid(),
                OrderId = id,
                ItemSubtotal = total,
                TaxCollected = 0m,
                TotalReceived = total,
                MarketplaceFee = marketplaceFee,
                MarketplaceFeeSource = FinanceSource.Settled,
                ProductionCost = productionCost,
                ProductionCostSource = ProductionCostSource.Actual,
                Currency = "USD"
            },
            Lines = [Line(id, externalId, $"SKU-{externalId}", externalId, 1, total, null)]
        };
    }

    private static EbayOrderLine Line(
        Guid orderId,
        string itemId,
        string sku,
        string title,
        int quantity,
        decimal price,
        string? imageUrl) => new()
        {
            Id = Guid.NewGuid(),
            OrderId = orderId,
            LineItemId = $"line-{Guid.NewGuid():N}",
            ItemId = itemId,
            Sku = sku,
            Title = title,
            Quantity = quantity,
            Price = price,
            ImageUrl = imageUrl
        };
}

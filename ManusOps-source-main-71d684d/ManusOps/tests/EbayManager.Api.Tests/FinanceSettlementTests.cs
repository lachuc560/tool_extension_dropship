using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Finance;
using EbayManager.Api.Features.Orders;
using EbayManager.Api.Integrations.Ebay;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

public class FinanceSettlementTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;
    private static readonly JsonSerializerOptions Json = TestAuth.Json;

    public FinanceSettlementTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Sync_matches_sale_fee_into_order_finance_as_settled_and_is_idempotent()
    {
        var (client, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        _factory.FakeSell.ClearOrdersAndFinance();
        var orderId = $"fin-{Guid.NewGuid():N}";
        _factory.FakeSell.AddOrders(new RemoteOrder
        {
            OrderId = orderId,
            Total = 42.50m,
            Currency = "USD",
            PaymentStatus = "PAID",
            FulfillmentStatus = "NOT_STARTED",
            CreationDate = DateTimeOffset.UtcNow.AddHours(-3),
            LastModified = DateTimeOffset.UtcNow.AddHours(-2),
            ItemSubtotal = 35.00m,
            ShippingPaidByBuyer = 5.00m,
            TaxCollected = 2.50m,
            Lines = [new RemoteOrderLine { LineItemId = $"{orderId}-1", Title = "Tee", Quantity = 1, Price = 35.00m, Sku = "FINSKU" }]
        });
        await SyncOrdersAsync(accountId);

        var payoutId = $"po-{Guid.NewGuid():N}"[..20];
        _factory.FakeSell.AddPayouts(new RemotePayout
        {
            PayoutId = payoutId,
            Amount = 36.75m,
            Currency = "USD",
            Status = "SUCCEEDED",
            PayoutDate = DateTimeOffset.UtcNow.AddHours(-1),
            TransactionCount = 1
        });
        _factory.FakeSell.AddTransactions(
            new RemoteTransaction
            {
                TransactionId = $"tx-{Guid.NewGuid():N}"[..20],
                PayoutId = payoutId,
                OrderId = orderId,
                TransactionType = "SALE",
                Amount = 36.75m,
                TotalFeeAmount = 5.75m,
                Currency = "USD",
                TransactionDate = DateTimeOffset.UtcNow.AddHours(-2)
            },
            new RemoteTransaction
            {
                TransactionId = $"tx-{Guid.NewGuid():N}"[..20],
                TransactionType = "NON_SALE_CHARGE",
                Amount = -2.00m,
                Currency = "USD",
                TransactionDate = DateTimeOffset.UtcNow.AddHours(-2),
                Memo = "Ad fee"
            });

        var first = await SyncFinanceAsync(accountId);
        Assert.Equal(1, first.Payouts);
        Assert.Equal(2, first.Transactions);
        Assert.Equal(1, first.Matched);

        // Phí sàn của đơn chuyển sang Settled với số thật từ transaction
        var orders = await client.GetFromJsonAsync<JsonElement>("/api/orders");
        var row = orders.EnumerateArray().First(o => o.GetProperty("ebayOrderId").GetString() == orderId);
        var finance = row.GetProperty("finance");
        Assert.Equal(5.75m, finance.GetProperty("marketplaceFee").GetDecimal());
        Assert.Equal("Settled", finance.GetProperty("marketplaceFeeSource").GetString());

        // Idempotent: sync lại không nhân đôi payout/transaction
        await SyncFinanceAsync(accountId);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(1, await db.Payouts.CountAsync(p => p.ExternalPayoutId == payoutId));
        Assert.Equal(2, await db.SettlementTransactions.CountAsync(t => t.EbayAccountId == accountId &&
            (t.ExternalPayoutId == payoutId || t.Memo == "Ad fee")));

        // NON_SALE_CHARGE không có order id = khoản cấp cửa hàng → TỰ phân loại, KHÔNG bắt đối chiếu tay.
        var storeCharges = await client.GetFromJsonAsync<JsonElement>("/api/finance/transactions?matchStatus=StoreCharge");
        Assert.Contains(storeCharges.EnumerateArray(), t => t.GetProperty("memo").GetString() == "Ad fee");
        var stillUnmatched = await client.GetFromJsonAsync<JsonElement>("/api/finance/transactions?matchStatus=Unmatched");
        Assert.DoesNotContain(stillUnmatched.EnumerateArray(), t => t.GetProperty("memo").GetString() == "Ad fee");

        // Settlement summary có payout + phí đã đối chiếu
        var summary = await client.GetFromJsonAsync<JsonElement>("/api/finance/settlement-summary?days=30");
        Assert.True(summary.GetProperty("payoutTotal").GetDecimal() >= 36.75m);
        Assert.True(summary.GetProperty("settledFeeTotal").GetDecimal() >= 5.75m);
        // Phí cửa hàng vào ô riêng, KHÔNG làm phồng hàng chờ đối chiếu tay.
        Assert.Equal(0, summary.GetProperty("unmatchedCount").GetInt32());
        Assert.True(summary.GetProperty("storeChargeCount").GetInt32() >= 1);
        Assert.Equal(-2.00m, summary.GetProperty("storeChargeTotal").GetDecimal());
    }

    [Fact]
    public async Task Sync_stores_seller_funds_summary_and_balance_returns_it()
    {
        var (client, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        _factory.FakeSell.FundsSummary = new RemoteFundsSummary
        {
            TotalFunds = -5.30m,
            AvailableFunds = -5.30m,
            ProcessingFunds = 0m,
            OnHoldFunds = 0m,
            Currency = "USD"
        };

        await SyncFinanceAsync(accountId);

        var balance = await client.GetFromJsonAsync<JsonElement>("/api/finance/balance");
        var store = balance.GetProperty("stores").EnumerateArray().First(s => s.GetProperty("ebayAccountId").GetGuid() == accountId);
        Assert.Equal(-5.30m, store.GetProperty("totalFunds").GetDecimal());
        Assert.Equal(-5.30m, store.GetProperty("availableFunds").GetDecimal());
        Assert.Equal("USD", store.GetProperty("fundsCurrency").GetString());
        Assert.NotEqual(JsonValueKind.Null, store.GetProperty("fundsSyncedAt").ValueKind);
    }

    [Fact]
    public async Task Order_detail_returns_settlement_and_payout_info()
    {
        var (client, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        _factory.FakeSell.ClearOrdersAndFinance();
        var orderId = $"po-ord-{Guid.NewGuid():N}"[..20];
        _factory.FakeSell.AddOrders(new RemoteOrder
        {
            OrderId = orderId,
            Total = 100m,
            Currency = "USD",
            PaymentStatus = "PAID",
            FulfillmentStatus = "FULFILLED",
            CreationDate = DateTimeOffset.UtcNow.AddDays(-10),
            LastModified = DateTimeOffset.UtcNow.AddDays(-9),
            Lines = [new RemoteOrderLine { LineItemId = $"{orderId}-1", Title = "Driver", Quantity = 1, Price = 100m, Sku = "PAYSKU" }]
        });
        await SyncOrdersAsync(accountId);

        var payoutId = $"po-{Guid.NewGuid():N}"[..20];
        _factory.FakeSell.AddPayouts(new RemotePayout
        {
            PayoutId = payoutId,
            Amount = 85m,
            Currency = "USD",
            Status = "SUCCEEDED",
            PayoutDate = DateTimeOffset.UtcNow.AddDays(-7),
            TransactionCount = 1
        });
        _factory.FakeSell.AddTransactions(new RemoteTransaction
        {
            TransactionId = $"tx-{Guid.NewGuid():N}"[..20],
            PayoutId = payoutId,
            OrderId = orderId,
            TransactionType = "SALE",
            // Đúng ngữ nghĩa eBay Finances: amount = số ĐÃ TRỪ phí (85), totalFeeAmount = phí (15); tổng đơn 100.
            Amount = 85m,
            TotalFeeAmount = 15m,
            Currency = "USD",
            TransactionDate = DateTimeOffset.UtcNow.AddDays(-8)
        });
        await SyncFinanceAsync(accountId);

        var orders = await client.GetFromJsonAsync<JsonElement>("/api/orders");
        var internalId = orders.EnumerateArray().First(o => o.GetProperty("ebayOrderId").GetString() == orderId).GetProperty("id").GetGuid();
        var detail = await client.GetFromJsonAsync<JsonElement>($"/api/orders/{internalId}");
        var settlement = detail.GetProperty("settlement");
        // saleAmount = người mua thanh toán (net + phí), saleNet = đúng số eBay đã trừ phí — không trừ phí hai lần.
        Assert.Equal(100m, settlement.GetProperty("saleAmount").GetDecimal());
        Assert.Equal(15m, settlement.GetProperty("saleFee").GetDecimal());
        Assert.Equal(85m, settlement.GetProperty("saleNet").GetDecimal());
        Assert.Equal(payoutId, settlement.GetProperty("payoutExternalId").GetString());
        Assert.Equal("SUCCEEDED", settlement.GetProperty("payoutStatus").GetString());
        Assert.NotEqual(JsonValueKind.Null, settlement.GetProperty("payoutDate").ValueKind);
    }

    [Fact]
    public async Task Manual_match_applies_fee_writes_audit_and_ignore_conflicts_on_matched()
    {
        var (client, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        _factory.FakeSell.ClearOrdersAndFinance();
        var orderId = $"man-{Guid.NewGuid():N}";
        _factory.FakeSell.AddOrders(new RemoteOrder
        {
            OrderId = orderId,
            Total = 20m,
            PaymentStatus = "PAID",
            FulfillmentStatus = "NOT_STARTED",
            CreationDate = DateTimeOffset.UtcNow.AddHours(-2),
            LastModified = DateTimeOffset.UtcNow.AddHours(-1),
            Lines = [new RemoteOrderLine { LineItemId = $"{orderId}-1", Title = "Mug", Quantity = 1, Price = 20m }]
        });
        await SyncOrdersAsync(accountId);

        // SALE nhưng sàn không ghi orderId = bất thường thật (khác phí cửa hàng) → vẫn vào hàng chờ người kiểm tra
        var externalTx = $"tx-{Guid.NewGuid():N}"[..20];
        _factory.FakeSell.AddTransactions(new RemoteTransaction
        {
            TransactionId = externalTx,
            TransactionType = "SALE",
            Amount = 17.10m,
            TotalFeeAmount = 2.90m,
            Currency = "USD",
            TransactionDate = DateTimeOffset.UtcNow.AddMinutes(-30)
        });
        await SyncFinanceAsync(accountId);

        var unmatched = await client.GetFromJsonAsync<JsonElement>("/api/finance/transactions?matchStatus=Unmatched");
        var tx = unmatched.EnumerateArray().First(t => t.GetProperty("externalTransactionId").GetString() == externalTx);
        var txId = tx.GetProperty("id").GetGuid();

        var orders = await client.GetFromJsonAsync<JsonElement>("/api/orders");
        var orderGuid = orders.EnumerateArray().First(o => o.GetProperty("ebayOrderId").GetString() == orderId)
            .GetProperty("id").GetGuid();

        // Match tay
        var matched = await client.PostAsJsonAsync($"/api/finance/transactions/{txId}/match", new { orderId = orderGuid });
        matched.EnsureSuccessStatusCode();
        var dto = await matched.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Equal("ManualMatched", dto.GetProperty("matchStatus").GetString());

        var after = await client.GetFromJsonAsync<JsonElement>("/api/orders");
        var finance = after.EnumerateArray().First(o => o.GetProperty("ebayOrderId").GetString() == orderId).GetProperty("finance");
        Assert.Equal(2.90m, finance.GetProperty("marketplaceFee").GetDecimal());
        Assert.Equal("Settled", finance.GetProperty("marketplaceFeeSource").GetString());

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.True(await db.AuditLogs.AnyAsync(a => a.Action == "settlement.match" && a.EntityId == orderGuid.ToString()));
        }

        // Đã match → không thể ignore
        var ignore = await client.PostAsync($"/api/finance/transactions/{txId}/ignore", null);
        Assert.Equal(HttpStatusCode.Conflict, ignore.StatusCode);

        // Sync lại không ghi đè match tay
        await SyncFinanceAsync(accountId);
        var still = await client.GetFromJsonAsync<JsonElement>("/api/finance/transactions");
        Assert.Equal("ManualMatched", still.EnumerateArray()
            .First(t => t.GetProperty("externalTransactionId").GetString() == externalTx)
            .GetProperty("matchStatus").GetString());
    }

    [Fact]
    public async Task Pnl_follows_spec_formula_with_coverage_and_unassigned_row()
    {
        var (client, _, productId, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        _factory.FakeSell.ClearOrdersAndFinance();
        var product = await client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}");
        var sku = product.GetProperty("sku").GetString()!;

        // Sổ giá vốn effective-dated: 7.00 từ 30 ngày trước
        var cogs = await client.PostAsJsonAsync($"/api/products/{productId}/cogs", new
        {
            costPrice = 7.00m,
            effectiveFrom = DateTimeOffset.UtcNow.AddDays(-30)
        });
        cogs.EnsureSuccessStatusCode();

        var orderId = $"pnl-{Guid.NewGuid():N}";
        _factory.FakeSell.AddOrders(new RemoteOrder
        {
            OrderId = orderId,
            Total = 42.50m,
            Currency = "USD",
            PaymentStatus = "PAID",
            FulfillmentStatus = "NOT_STARTED",
            CreationDate = DateTimeOffset.UtcNow.AddDays(-2),
            LastModified = DateTimeOffset.UtcNow.AddDays(-1),
            ItemSubtotal = 35.00m,
            ShippingPaidByBuyer = 5.00m,
            TaxCollected = 2.50m,
            Discount = 0m,
            Lines = [new RemoteOrderLine { LineItemId = $"{orderId}-1", Title = "Widget", Quantity = 2, Price = 17.50m, Sku = sku }]
        });
        await SyncOrdersAsync(accountId);

        _factory.FakeSell.AddTransactions(new RemoteTransaction
        {
            TransactionId = $"tx-{Guid.NewGuid():N}"[..20],
            OrderId = orderId,
            TransactionType = "SALE",
            Amount = 36.75m,
            TotalFeeAmount = 5.75m,
            Currency = "USD",
            TransactionDate = DateTimeOffset.UtcNow.AddHours(-6)
        });
        await SyncFinanceAsync(accountId);

        var report = await client.GetFromJsonAsync<JsonElement>($"/api/finance/pnl?days=7&groupBy=assignee&shopId={accountId}");
        var coverage = report.GetProperty("coverage");
        Assert.Equal(1, coverage.GetProperty("orders").GetInt32());
        Assert.Equal(1, coverage.GetProperty("withCogs").GetInt32());
        Assert.Equal(1, coverage.GetProperty("withSettledFee").GetInt32());
        Assert.Equal(100, coverage.GetProperty("cogsPct").GetInt32());
        Assert.Equal(100, coverage.GetProperty("feePct").GetInt32());

        // Đơn chưa gán → hàng "Chưa gán" với unassigned = true
        var row = report.GetProperty("rows").EnumerateArray().First();
        Assert.True(row.GetProperty("unassigned").GetBoolean());

        // Công thức mục 5:
        // revenue = 35 + 5 − 0 = 40 (thuế không cộng)
        // netProfit = thực nhận − COGS = (42.50 − 2.50 thuế sàn thu hộ − 5.75) − 14.00 = 20.25
        // margin = 20.25 / 40 = 50.6%
        Assert.Equal(40.00m, row.GetProperty("revenue").GetDecimal());
        Assert.Equal(5.75m, row.GetProperty("settledFees").GetDecimal());
        Assert.Equal(14.00m, row.GetProperty("cogs").GetDecimal());
        Assert.Equal(20.25m, row.GetProperty("netProfit").GetDecimal());
        Assert.Equal(50.6m, row.GetProperty("marginPct").GetDecimal());

        // UI-13: strip tổng — cộng từ rows, biên qua FinanceMath.Margin (1 nhóm nên khớp row)
        var totals = report.GetProperty("totals");
        Assert.Equal(1, totals.GetProperty("orders").GetInt32());
        Assert.Equal(40.00m, totals.GetProperty("revenue").GetDecimal());
        Assert.Equal(20.25m, totals.GetProperty("netProfit").GetDecimal());
        Assert.Equal(50.6m, totals.GetProperty("marginPct").GetDecimal());
    }

    [Fact]
    public async Task Balance_and_cogs_coverage_report_real_numbers_only()
    {
        var (client, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        _factory.FakeSell.ClearOrdersAndFinance();

        _factory.FakeSell.AddPayouts(
            new RemotePayout { PayoutId = $"po-{Guid.NewGuid():N}"[..20], Amount = 100m, Status = "SUCCEEDED", PayoutDate = DateTimeOffset.UtcNow.AddDays(-3) },
            new RemotePayout { PayoutId = $"po-{Guid.NewGuid():N}"[..20], Amount = 40m, Status = "INITIATED", PayoutDate = DateTimeOffset.UtcNow.AddHours(-4) });

        var heldOrder = $"hold-{Guid.NewGuid():N}";
        var missingSku = $"MISS-{Guid.NewGuid():N}"[..12];
        _factory.FakeSell.AddOrders(new RemoteOrder
        {
            OrderId = heldOrder,
            Total = 25m,
            PaymentStatus = "PAID",
            FulfillmentStatus = "NOT_STARTED",
            CreationDate = DateTimeOffset.UtcNow.AddDays(-1),
            LastModified = DateTimeOffset.UtcNow.AddHours(-12),
            PaymentHoldReason = "New seller hold",
            Lines = [new RemoteOrderLine { LineItemId = $"{heldOrder}-1", Title = "No-COGS item", Quantity = 1, Price = 25m, Sku = missingSku }]
        });
        await SyncOrdersAsync(accountId);
        await SyncFinanceAsync(accountId);

        var balance = await client.GetFromJsonAsync<JsonElement>($"/api/finance/balance?shopId={accountId}");
        Assert.Equal(100m, balance.GetProperty("paidOut").GetDecimal());
        Assert.Equal(40m, balance.GetProperty("processing").GetDecimal());
        Assert.Equal(25m, balance.GetProperty("holdAmount").GetDecimal());
        Assert.Equal(1, balance.GetProperty("holdOrders").GetInt32());

        // COGS coverage: SKU không khớp product nội bộ → nằm danh sách thiếu, doanh thu thật
        var cogsCoverage = await client.GetFromJsonAsync<JsonElement>($"/api/finance/cogs-coverage?days=7&shopId={accountId}");
        Assert.Equal(0, cogsCoverage.GetProperty("withCogs").GetInt32());
        var miss = cogsCoverage.GetProperty("missing").EnumerateArray()
            .First(m => m.GetProperty("sku").GetString() == missingSku);
        Assert.Equal(25m, miss.GetProperty("revenue").GetDecimal());
    }

    [Fact]
    public async Task Employee_blocked_accountant_allowed_on_finance_endpoints()
    {
        var (adminClient, teamId, _, _) = await TestAuth.SeedListingContextAsync(_factory);
        _factory.FakeSell.ClearOrdersAndFinance();

        var employeeEmail = $"nv-{Guid.NewGuid():N}@test.local";
        (await adminClient.PostAsJsonAsync("/api/users", new
        {
            email = employeeEmail, password = "NhanVien12345!", displayName = "NV Fin", role = "Employee", teamId
        })).EnsureSuccessStatusCode();
        var accountantEmail = $"kt-{Guid.NewGuid():N}@test.local";
        (await adminClient.PostAsJsonAsync("/api/users", new
        {
            email = accountantEmail, password = "KeToan12345!", displayName = "KT Fin", role = "Accountant", teamId
        })).EnsureSuccessStatusCode();

        var employee = _factory.CreateClient();
        employee.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue(
            "Bearer", await TestAuth.LoginAsync(employee, employeeEmail, "NhanVien12345!"));
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.GetAsync("/api/finance/pnl")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.GetAsync("/api/finance/payouts")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.PostAsync("/api/finance/sync", null)).StatusCode);

        var accountant = _factory.CreateClient();
        accountant.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue(
            "Bearer", await TestAuth.LoginAsync(accountant, accountantEmail, "KeToan12345!"));
        (await accountant.GetAsync("/api/finance/pnl")).EnsureSuccessStatusCode();
        (await accountant.GetAsync("/api/finance/settlement-summary")).EnsureSuccessStatusCode();
        (await accountant.GetAsync("/api/finance/balance")).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Sync_stores_ad_fee_breakdown_and_order_settlement_returns_it()
    {
        var (client, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        _factory.FakeSell.ClearOrdersAndFinance();
        var withAds = $"ads-{Guid.NewGuid():N}"[..20];
        var noBreakdown = $"nad-{Guid.NewGuid():N}"[..20];
        _factory.FakeSell.AddOrders(
            new RemoteOrder
            {
                OrderId = withAds,
                Total = 30.00m,
                Currency = "USD",
                PaymentStatus = "PAID",
                FulfillmentStatus = "NOT_STARTED",
                CreationDate = DateTimeOffset.UtcNow.AddHours(-4),
                LastModified = DateTimeOffset.UtcNow.AddHours(-3),
                Lines = [new RemoteOrderLine { LineItemId = $"{withAds}-1", Title = "Ads tee", Quantity = 1, Price = 30.00m, Sku = "ADSKU" }]
            },
            new RemoteOrder
            {
                OrderId = noBreakdown,
                Total = 20.00m,
                Currency = "USD",
                PaymentStatus = "PAID",
                FulfillmentStatus = "NOT_STARTED",
                CreationDate = DateTimeOffset.UtcNow.AddHours(-4),
                LastModified = DateTimeOffset.UtcNow.AddHours(-3),
                Lines = [new RemoteOrderLine { LineItemId = $"{noBreakdown}-1", Title = "Plain tee", Quantity = 1, Price = 20.00m, Sku = "NADSKU" }]
            });
        await SyncOrdersAsync(accountId);

        _factory.FakeSell.AddTransactions(
            new RemoteTransaction
            {
                TransactionId = $"tx-{Guid.NewGuid():N}"[..20],
                OrderId = withAds,
                TransactionType = "SALE",
                Amount = 30.00m,
                TotalFeeAmount = 6.50m,
                AdFeeAmount = 2.10m,
                Currency = "USD",
                TransactionDate = DateTimeOffset.UtcNow.AddHours(-1)
            },
            new RemoteTransaction
            {
                TransactionId = $"tx-{Guid.NewGuid():N}"[..20],
                OrderId = noBreakdown,
                TransactionType = "SALE",
                Amount = 20.00m,
                TotalFeeAmount = 3.00m,
                AdFeeAmount = null, // sàn không trả breakdown → null, KHÔNG suy ra 0
                Currency = "USD",
                TransactionDate = DateTimeOffset.UtcNow.AddHours(-1)
            });
        await SyncFinanceAsync(accountId);

        // DB lưu AdFeeAmount đúng theo transaction
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var stored = await db.SettlementTransactions.FirstAsync(t => t.ExternalOrderId == withAds);
            Assert.Equal(2.10m, stored.AdFeeAmount);
            var plain = await db.SettlementTransactions.FirstAsync(t => t.ExternalOrderId == noBreakdown);
            Assert.Null(plain.AdFeeAmount);
        }

        // Settlement của đơn trả adFee; đơn không có breakdown trả null (UI hiện "·")
        var orders = await client.GetFromJsonAsync<JsonElement>("/api/orders");
        var adRow = orders.EnumerateArray().First(o => o.GetProperty("ebayOrderId").GetString() == withAds);
        Assert.Equal(2.10m, adRow.GetProperty("settlement").GetProperty("adFee").GetDecimal());
        var plainRow = orders.EnumerateArray().First(o => o.GetProperty("ebayOrderId").GetString() == noBreakdown);
        Assert.Equal(JsonValueKind.Null, plainRow.GetProperty("settlement").GetProperty("adFee").ValueKind);
    }

    private async Task SyncOrdersAsync(Guid accountId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var account = await db.EbayAccounts.FirstAsync(a => a.Id == accountId);
        await scope.ServiceProvider.GetRequiredService<OrderService>().SyncAccountAsync(account, CancellationToken.None);
    }

    private async Task<FinanceSyncResult> SyncFinanceAsync(Guid accountId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var account = await db.EbayAccounts.FirstAsync(a => a.Id == accountId);
        return await scope.ServiceProvider.GetRequiredService<FinanceSyncService>().SyncAccountAsync(account, CancellationToken.None);
    }
}

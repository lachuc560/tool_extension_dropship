using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Finance;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

/// <summary>
/// L14 (2026-09-04): dòng phí cửa hàng đồng bộ TRƯỚC khi có StoreCharge vẫn mang Unmatched và không được kéo lại
/// (đồng bộ chỉ lấy giao dịch sau mốc). Lượt đồng bộ tài chính kế tiếp phải tự xếp lại, không cần SQL tay.
/// Lớp riêng để dùng DB riêng.
/// </summary>
public class FinanceStoreChargeSelfHealTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public FinanceStoreChargeSelfHealTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Legacy_unmatched_store_fee_is_reclassified_on_next_sync_but_orphan_sale_stays_for_review()
    {
        var (_, teamId, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);

        using (var seed = _factory.Services.CreateScope())
        {
            var db = seed.ServiceProvider.GetRequiredService<AppDbContext>();
            // Dữ liệu cũ: phí thuê shop không mã đơn, bị xếp Unmatched từ bản trước.
            db.SettlementTransactions.Add(new SettlementTransaction
            {
                Id = Guid.NewGuid(), TeamId = teamId, EbayAccountId = accountId, ExternalTransactionId = "INVOICE-legacy-1",
                TransactionType = "NON_SALE_CHARGE", Amount = -4.95m, Currency = "USD",
                TransactionDate = DateTimeOffset.UtcNow.AddDays(-40), MatchStatus = TransactionMatchStatus.Unmatched, Memo = "Store subscription"
            });
            // Dữ liệu cũ: SALE thiếu mã đơn — bất thường thật, phải GIỮ để người kiểm tra.
            db.SettlementTransactions.Add(new SettlementTransaction
            {
                Id = Guid.NewGuid(), TeamId = teamId, EbayAccountId = accountId, ExternalTransactionId = "tx-orphan-sale",
                TransactionType = "SALE", Amount = 17.10m, FeeAmount = 2.90m, Currency = "USD",
                TransactionDate = DateTimeOffset.UtcNow.AddDays(-40), MatchStatus = TransactionMatchStatus.Unmatched
            });
            // Kế toán đã bỏ qua: không được đụng.
            db.SettlementTransactions.Add(new SettlementTransaction
            {
                Id = Guid.NewGuid(), TeamId = teamId, EbayAccountId = accountId, ExternalTransactionId = "INVOICE-ignored",
                TransactionType = "NON_SALE_CHARGE", Amount = -1.00m, Currency = "USD",
                TransactionDate = DateTimeOffset.UtcNow.AddDays(-40), MatchStatus = TransactionMatchStatus.Ignored
            });
            await db.SaveChangesAsync();
        }

        FinanceSyncResult result;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var account = await db.EbayAccounts.FirstAsync(a => a.Id == accountId);
            result = await scope.ServiceProvider.GetRequiredService<FinanceSyncService>().SyncAccountAsync(account, CancellationToken.None);
        }

        Assert.Equal(1, result.Reclassified);
        using var verify = _factory.Services.CreateScope();
        var rows = await verify.ServiceProvider.GetRequiredService<AppDbContext>().SettlementTransactions.AsNoTracking()
            .Where(t => t.EbayAccountId == accountId).ToDictionaryAsync(t => t.ExternalTransactionId, t => t.MatchStatus);
        Assert.Equal(TransactionMatchStatus.StoreCharge, rows["INVOICE-legacy-1"]);
        Assert.Equal(TransactionMatchStatus.Unmatched, rows["tx-orphan-sale"]);
        Assert.Equal(TransactionMatchStatus.Ignored, rows["INVOICE-ignored"]);
    }
}

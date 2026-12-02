using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Trending;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

/// <summary>TR.6: walmart.com chặn truy cập từ VN → sản phẩm Walmart "Đã chọn" được máy chủ nhập thẳng vào Kho nguồn bằng dữ liệu ZIK.</summary>
public class WalmartZikImporterTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public WalmartZikImporterTests(CustomWebAppFactory factory) => _factory = factory;

    [Fact]
    public async Task Shortlisted_walmart_item_is_imported_into_the_choosers_team_and_a_missing_price_is_reported_once_a_day()
    {
        var walmartId = Random.Shared.NextInt64(100_000_000, 999_999_999).ToString();
        var (userId, teamId) = await UserAsync();
        Guid ready, noPrice;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var item = Walmart(walmartId, userId, 14.97m);
            var missing = Walmart(Random.Shared.NextInt64(100_000_000, 999_999_999).ToString(), userId, null);
            db.TrendingItems.AddRange(item, missing);
            await db.SaveChangesAsync();
            (ready, noPrice) = (item.Id, missing.Id);
        }

        Assert.Equal(1, await RunAsync());

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var item = await db.TrendingItems.SingleAsync(i => i.Id == ready);
            Assert.Equal(TrendingStatus.Imported, item.Status);
            var source = await db.SourceProducts.SingleAsync(s => s.Id == item.SourceProductId);
            Assert.Equal(("Walmart", walmartId, $"https://www.walmart.com/ip/{walmartId}", 14.97m, teamId, userId),
                (source.Source, source.SourceProductId, source.SourceUrl, source.Price, source.TeamId, source.ImportedByUserId));
            Assert.Contains("i5.walmartimages.com", source.ImagesJson);
            var done = await db.AgentTasks.SingleAsync(t => t.TrendingItemId == ready);
            Assert.Equal((AgentTaskType.Import, AgentTaskStatus.Done, WalmartZikImporter.ImportedBy), (done.Type, done.Status, done.CompletedBy));

            Assert.Equal(TrendingStatus.Shortlisted, (await db.TrendingItems.SingleAsync(i => i.Id == noPrice)).Status);
            var failed = await db.AgentTasks.SingleAsync(t => t.TrendingItemId == noPrice);
            Assert.Equal(AgentTaskStatus.Failed, failed.Status);
            Assert.Contains("chưa có giá", failed.Error);
        }

        // Lượt kế (mỗi phút) không thử lại dòng vừa thất bại — đợi 1 ngày.
        Assert.Equal(0, await RunAsync());
        await using var check = _factory.Services.CreateAsyncScope();
        Assert.Equal(1, await check.ServiceProvider.GetRequiredService<AppDbContext>().AgentTasks.CountAsync(t => t.TrendingItemId == noPrice));
    }

    private async Task<int> RunAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<WalmartZikImporter>().RunAsync(CancellationToken.None);
    }

    private async Task<(Guid User, Guid Team)> UserAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var team = new Team { Id = Guid.NewGuid(), Name = $"Walmart team {Guid.NewGuid():N}"[..20] };
        var user = new User
        {
            Id = Guid.NewGuid(),
            TeamId = team.Id,
            Email = $"walmart-{Guid.NewGuid():N}@test.local",
            PasswordHash = "x",
            DisplayName = "Walmart picker",
            Role = UserRole.TeamAdmin
        };
        db.Teams.Add(team);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return (user.Id, team.Id);
    }

    private TrendingItem Walmart(string walmartId, Guid userId, decimal? price) => new()
    {
        Id = Guid.NewGuid(),
        Supplier = TrendingSupplier.Walmart,
        SupplierItemId = walmartId,
        SupplierUrl = TrendingMapper.WalmartUrl(walmartId),
        SupplierTitle = "Patio Umbrella Base 40 lb",
        SupplierPrice = price,
        SupplierImageUrl = "https://i5.walmartimages.com/seo/umbrella.jpg",
        EbayItemId = Random.Shared.NextInt64(100000000000, 999999999999).ToString(),
        EbayUrl = "https://www.ebay.com/itm/1",
        EbayTitle = "Umbrella base",
        EbayPrice = 29.99m,
        Status = TrendingStatus.Shortlisted,
        StatusChangedByUserId = userId,
        StatusChangedAt = _factory.Clock.Now,
        Origin = TrendingOrigin.ZikExplorer
    };
}

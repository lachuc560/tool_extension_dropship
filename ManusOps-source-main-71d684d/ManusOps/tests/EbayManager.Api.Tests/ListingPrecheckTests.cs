using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

public class ListingPrecheckTests(CustomWebAppFactory factory) : IClassFixture<CustomWebAppFactory>
{
    private async Task MutateAsync(Action<AppDbContext> mutate)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        mutate(db);
        await db.SaveChangesAsync();
    }

    private static async Task<JsonElement[]> CheckAsync(HttpClient client, Guid[] products, Guid[] accounts)
    {
        var response = await client.PostAsJsonAsync("/api/listings/precheck", new { productIds = products, ebayAccountIds = accounts, categoryId = "1234" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray().ToArray();
    }

    [Fact]
    public async Task Precheck_is_read_only_and_bulk_remains_idempotent_and_draft()
    {
        var (client, _, product, account) = await TestAuth.SeedListingContextAsync(factory);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var counts = (db.Listings.Count(), db.AuditLogs.Count(), db.ListingOperationLogs.Count());
        var item = Assert.Single(await CheckAsync(client, [product, product], [account, account]));
        Assert.Equal("Ok", item.GetProperty("outcome").GetString());
        Assert.Equal(product, item.GetProperty("productId").GetGuid());
        Assert.Equal(account, item.GetProperty("ebayAccountId").GetGuid());
        Assert.Equal(5, item.EnumerateObject().Count());
        Assert.Empty(item.GetProperty("missingAspects").EnumerateArray());
        Assert.Empty(item.GetProperty("warnings").EnumerateArray());
        Assert.Equal(counts, (db.Listings.Count(), db.AuditLogs.Count(), db.ListingOperationLogs.Count()));
        var request = new { productIds = new[] { product }, targets = new[] { new { ebayAccountId = account } }, categoryId = "1234" };
        var first = await client.PostAsJsonAsync("/api/listings/bulk", request);
        Assert.Equal(1, (await first.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("created").GetInt32());
        Assert.Equal("Duplicate", Assert.Single(await CheckAsync(client, [product], [account])).GetProperty("outcome").GetString());
        var second = await client.PostAsJsonAsync("/api/listings/bulk", request);
        Assert.Equal(1, (await second.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("skipped").GetInt32());
        Assert.Equal(ListingStatus.Draft, Assert.Single(db.Listings.Where(l => l.ProductId == product)).Status);
    }

    [Theory]
    [InlineData("ProductNotReady", "product_not_ready", 409)]
    [InlineData("StoreNotActive", "store_not_active", 409)]
    [InlineData("TeamMismatch", "validation_error", 400)]
    public async Task Precheck_and_create_share_rejections(string outcome, string code, int status)
    {
        var (client, _, product, account) = await TestAuth.SeedListingContextAsync(factory);
        await MutateAsync(db =>
        {
            if (outcome == "ProductNotReady") db.Products.Single(p => p.Id == product).SourceProductId = Guid.NewGuid();
            if (outcome == "StoreNotActive") db.EbayAccounts.Single(a => a.Id == account).Status = EbayAccountStatus.NeedsReconnect;
            if (outcome == "TeamMismatch")
            {
                var other = new Team { Id = Guid.NewGuid(), Name = "Team khác" };
                db.Teams.Add(other);
                db.EbayAccounts.Single(a => a.Id == account).TeamId = other.Id;
            }
        });
        Assert.Equal(outcome, Assert.Single(await CheckAsync(client, [product], [account])).GetProperty("outcome").GetString());
        var created = await client.PostAsJsonAsync("/api/listings", new { productId = product, ebayAccountId = account });
        Assert.Equal((HttpStatusCode)status, created.StatusCode);
        Assert.Contains(code, await created.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData(EbayAccountStatus.Expired)]
    [InlineData(EbayAccountStatus.Disconnected)]
    public async Task Non_active_shops_are_red(EbayAccountStatus status)
    {
        var (client, _, product, account) = await TestAuth.SeedListingContextAsync(factory);
        await MutateAsync(db => db.EbayAccounts.Single(a => a.Id == account).Status = status);
        Assert.Equal("StoreNotActive", Assert.Single(await CheckAsync(client, [product], [account])).GetProperty("outcome").GetString());
    }

    [Theory]
    [InlineData(ListingStatus.Draft, "Duplicate")]
    [InlineData(ListingStatus.Published, "Duplicate")]
    [InlineData(ListingStatus.Ended, "Ok")]
    public async Task Duplicate_uses_normalized_sku_on_shop_and_excludes_ended(ListingStatus status, string outcome)
    {
        var (client, team, product, account) = await TestAuth.SeedListingContextAsync(factory);
        await MutateAsync(db =>
        {
            db.Products.Single(p => p.Id == product).Sku = "  mixed-case  ";
            db.Listings.Add(new Listing { Id = Guid.NewGuid(), TeamId = team, ProductId = Guid.NewGuid(), EbayAccountId = account, Sku = "MIXED-CASE", Status = status });
        });
        Assert.Equal(outcome, Assert.Single(await CheckAsync(client, [product], [account])).GetProperty("outcome").GetString());
    }

    [Fact]
    public async Task Imported_product_requires_images_ai_and_review_but_manual_product_keeps_existing_exemption()
    {
        var (client, _, product, account) = await TestAuth.SeedListingContextAsync(factory);
        Assert.Equal("Ok", Assert.Single(await CheckAsync(client, [product], [account])).GetProperty("outcome").GetString());
        await MutateAsync(db =>
        {
            var p = db.Products.Single(p => p.Id == product);
            p.SourceProductId = Guid.NewGuid();
            p.ImageProcessingStatus = ProcessingStatus.Ready;
            p.AiProcessingStatus = ProcessingStatus.Ready;
        });
        Assert.Equal("ProductNotReady", Assert.Single(await CheckAsync(client, [product], [account])).GetProperty("outcome").GetString());
        await MutateAsync(db => db.Products.Single(p => p.Id == product).ContentReviewedAt = DateTimeOffset.UtcNow);
        Assert.Equal("Ok", Assert.Single(await CheckAsync(client, [product], [account])).GetProperty("outcome").GetString());
    }

    [Theory]
    [InlineData(500, 200)]
    [InlineData(501, 400)]
    [InlineData(0, 400)]
    public async Task Validates_pair_limit(int count, int status)
    {
        var (client, team, product, account) = await TestAuth.SeedListingContextAsync(factory);
        var ids = Enumerable.Range(0, count).Select(_ => Guid.NewGuid()).ToArray();
        await MutateAsync(db => db.Products.AddRange(ids.Select(id => new Product { Id = id, TeamId = team, Sku = id.ToString() })));
        var response = await client.PostAsJsonAsync("/api/listings/precheck", new { productIds = ids, ebayAccountIds = new[] { account } });
        Assert.Equal((HttpStatusCode)status, response.StatusCode);
        if (status == 200) Assert.Equal(count, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetArrayLength());
        var noShops = await client.PostAsJsonAsync("/api/listings/precheck", new { productIds = new[] { product }, ebayAccountIds = Array.Empty<Guid>() });
        Assert.Equal(HttpStatusCode.BadRequest, noShops.StatusCode);
    }

    [Fact]
    public async Task Employee_only_gets_assigned_shops_and_account_list_keeps_all_table_metadata()
    {
        var (_, team, product, a1) = await TestAuth.SeedListingContextAsync(factory);
        var (_, _, _, a2) = await TestAuth.SeedListingContextAsync(factory);
        var (_, _, _, a3) = await TestAuth.SeedListingContextAsync(factory);
        var employees = new[] { "A", "B" }.Select(name => new User { Id = Guid.NewGuid(), TeamId = team, Email = $"{Guid.NewGuid()}@example.com", DisplayName = name, Role = UserRole.Employee, IsActive = true }).ToArray();
        Guid foreignProduct = Guid.NewGuid();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
            foreach (var user in employees) user.PasswordHash = hasher.HashPassword(user, "TestPassword123!");
            db.Users.AddRange(employees);
            db.EbayAccountAssignments.AddRange(new EbayAccountAssignment { EbayAccountId = a1, UserId = employees[0].Id }, new EbayAccountAssignment { EbayAccountId = a2, UserId = employees[0].Id }, new EbayAccountAssignment { EbayAccountId = a3, UserId = employees[1].Id });
            db.Listings.Add(new Listing { Id = Guid.NewGuid(), TeamId = team, ProductId = product, EbayAccountId = a1, Sku = "COUNT-METADATA" });
            db.EbayOrders.AddRange(new EbayOrder { Id = Guid.NewGuid(), TeamId = team, EbayAccountId = a1, EbayOrderId = "recent", OrderDate = DateTimeOffset.UtcNow.AddDays(-1) },
                new EbayOrder { Id = Guid.NewGuid(), TeamId = team, EbayAccountId = a1, EbayOrderId = "old", OrderDate = DateTimeOffset.UtcNow.AddDays(-31) });
            db.Products.Add(new Product { Id = foreignProduct, TeamId = Guid.NewGuid(), Sku = "PRIVATE" });
            await db.SaveChangesAsync();
        }
        for (var i = 0; i < employees.Length; i++)
        {
            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await TestAuth.LoginAsync(client, employees[i].Email, "TestPassword123!"));
            Guid[] visible = i == 0 ? [a1, a2] : [a3];
            var result = await CheckAsync(client, [product], [a1, a2, a3, Guid.NewGuid()]);
            Assert.Equal(visible.Order(), result.Select(x => x.GetProperty("ebayAccountId").GetGuid()).Order());
            Assert.Empty(await CheckAsync(client, [foreignProduct], [a1, a2, a3]));
            var shops = (await client.GetFromJsonAsync<JsonElement>("/api/ebay-accounts")).EnumerateArray().ToArray();
            Assert.Equal(visible.Order(), shops.Select(s => s.GetProperty("id").GetGuid()).Order());
            foreach (var shop in shops)
            {
                Assert.Equal(shop.GetProperty("id").GetGuid() == a1 ? 1 : 0, shop.GetProperty("listingCount").GetInt32());
                Assert.Equal(shop.GetProperty("id").GetGuid() == a1 ? 1 : 0, shop.GetProperty("orderCount30d").GetInt32());
                Assert.Equal("Active", shop.GetProperty("status").GetString());
                Assert.True(shop.GetProperty("accessTokenExpiresAt").GetDateTimeOffset() > DateTimeOffset.UtcNow);
                Assert.Single(shop.GetProperty("assignedUsers").EnumerateArray());
            }
        }
    }
}

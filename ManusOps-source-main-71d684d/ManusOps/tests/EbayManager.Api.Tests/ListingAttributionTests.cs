using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Orders;
using EbayManager.Api.Integrations.Ebay;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

/// <summary>Ghi công đơn cho người làm listing: theo mã item eBay, rồi theo SKU (listing / biến thể); không nối được → "Chưa rõ người làm".</summary>
public class ListingAttributionTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public ListingAttributionTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Orders_are_credited_to_the_listing_creator_not_the_store()
    {
        var (client, teamId, productId, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        _factory.FakeSell.ClearOrdersAndFinance();
        var tag = Guid.NewGuid().ToString("N")[..8];
        var itemA = $"11{Random.Shared.NextInt64(1_000_000_000, 9_999_999_999)}";
        var skuB = $"B{tag}".ToUpperInvariant();
        var variantSku = $"V{tag}-M-BLACK".ToUpperInvariant();
        Guid userA, userB;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            userA = AddUser(db, teamId, $"Người A {tag}");
            userB = AddUser(db, teamId, $"Người B {tag}");
            var variantProduct = new Product { Id = Guid.NewGuid(), TeamId = teamId, Sku = $"P{tag}".ToUpperInvariant(), Title = "Áo thun", SalePrice = 20m, Currency = "USD" };
            db.Products.Add(variantProduct);
            db.ProductVariants.Add(new ProductVariant { Id = Guid.NewGuid(), ProductId = variantProduct.Id, Size = "M", Color = "Black", Sku = variantSku, SalePrice = 20m });
            // A làm listing có mã item eBay; B làm listing SKU B và listing sản phẩm có biến thể.
            db.Listings.AddRange(
                NewListing(teamId, productId, accountId, userA, sku: $"A{tag}", itemId: itemA),
                NewListing(teamId, productId, accountId, userB, sku: skuB, itemId: null),
                NewListing(teamId, variantProduct.Id, accountId, userB, sku: variantProduct.Sku, itemId: $"99{tag}"));
            await db.SaveChangesAsync();
        }

        _factory.FakeSell.AddOrders(
            Order($"attr-a-{tag}", 40m, new RemoteOrderLine { LineItemId = $"a-{tag}", Title = "A", Quantity = 1, Price = 40m, ItemId = itemA, Sku = "KHAC" }),
            // SKU chữ thường vẫn khớp; item lạ không chặn việc khớp theo SKU.
            Order($"attr-b-{tag}", 25m, new RemoteOrderLine { LineItemId = $"b-{tag}", Title = "B", Quantity = 1, Price = 25m, ItemId = "123", Sku = skuB.ToLowerInvariant() }),
            Order($"attr-v-{tag}", 20m, new RemoteOrderLine { LineItemId = $"v-{tag}", Title = "V", Quantity = 1, Price = 20m, Sku = variantSku }),
            // Đơn hai dòng: dòng giá trị lớn hơn quyết định người được ghi công.
            Order($"attr-mix-{tag}", 70m,
                new RemoteOrderLine { LineItemId = $"m1-{tag}", Title = "nhỏ", Quantity = 1, Price = 10m, ItemId = itemA },
                new RemoteOrderLine { LineItemId = $"m2-{tag}", Title = "lớn", Quantity = 2, Price = 30m, Sku = skuB }),
            Order($"attr-x-{tag}", 15m, new RemoteOrderLine { LineItemId = $"x-{tag}", Title = "ngoài app", Quantity = 1, Price = 15m, ItemId = "555", Sku = "NGOAI-APP" }));
        await SyncOrdersAsync(accountId);

        var pnl = await client.GetFromJsonAsync<JsonElement>($"/api/finance/pnl?days=7&groupBy=creator&shopId={accountId}");
        var rows = pnl.GetProperty("rows").EnumerateArray().ToDictionary(r => r.GetProperty("key").GetString()!);
        Assert.Equal(1, rows[userA.ToString()].GetProperty("orders").GetInt32());
        Assert.Equal($"Người A {tag}", rows[userA.ToString()].GetProperty("label").GetString());
        Assert.Equal(3, rows[userB.ToString()].GetProperty("orders").GetInt32());
        var unknown = rows["none"];
        Assert.Equal("Chưa rõ người làm", unknown.GetProperty("label").GetString());
        Assert.True(unknown.GetProperty("unassigned").GetBoolean());
        Assert.Equal(1, unknown.GetProperty("orders").GetInt32());
        Assert.Equal(0m, rows[userB.ToString()].GetProperty("storeCharges").GetDecimal());

        var staff = await client.GetFromJsonAsync<JsonElement>("/api/analytics/staff?days=30");
        var staffRows = staff.GetProperty("rows").EnumerateArray().ToDictionary(r => r.GetProperty("userId").GetGuid());
        Assert.Equal(1, staffRows[userA].GetProperty("listingOrders").GetInt32());
        Assert.Equal(40m, staffRows[userA].GetProperty("listingRevenue").GetDecimal());
        Assert.Equal(1, staffRows[userA].GetProperty("listingsCreated").GetInt32());
        Assert.Equal(3, staffRows[userB].GetProperty("listingOrders").GetInt32());
        Assert.Equal(115m, staffRows[userB].GetProperty("listingRevenue").GetDecimal());
        Assert.Equal(0m, staffRows[userB].GetProperty("revenueManaged").GetDecimal());
        Assert.True(staff.GetProperty("unattributedOrders").GetInt32() >= 1);
        Assert.True(staff.GetProperty("orders").GetInt32() >= 5);
    }

    private static Guid AddUser(AppDbContext db, Guid teamId, string name)
    {
        var user = new User { Id = Guid.NewGuid(), TeamId = teamId, Email = $"{Guid.NewGuid():N}@test.local", DisplayName = name, Role = UserRole.Employee, IsActive = true };
        db.Users.Add(user);
        return user.Id;
    }

    private static Listing NewListing(Guid teamId, Guid productId, Guid accountId, Guid creator, string sku, string? itemId) => new()
    {
        Id = Guid.NewGuid(),
        TeamId = teamId,
        ProductId = productId,
        EbayAccountId = accountId,
        CreatedByUserId = creator,
        Sku = sku,
        Price = 20m,
        Status = itemId is null ? ListingStatus.Draft : ListingStatus.Published,
        EbayListingId = itemId,
        CorrelationId = Guid.NewGuid().ToString("N")
    };

    private static RemoteOrder Order(string id, decimal total, params RemoteOrderLine[] lines) => new()
    {
        OrderId = id,
        Total = total,
        Currency = "USD",
        PaymentStatus = "PAID",
        FulfillmentStatus = "NOT_STARTED",
        CreationDate = DateTimeOffset.UtcNow.AddDays(-1),
        LastModified = DateTimeOffset.UtcNow.AddHours(-1),
        ItemSubtotal = total,
        Lines = lines.ToList()
    };

    private async Task SyncOrdersAsync(Guid accountId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var account = await db.EbayAccounts.FirstAsync(a => a.Id == accountId);
        await scope.ServiceProvider.GetRequiredService<OrderService>().SyncAccountAsync(account, CancellationToken.None);
    }
}

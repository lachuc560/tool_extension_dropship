using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Common.Security;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Listings;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

internal static class TestAuth
{
    public static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public static async Task<string> LoginAsync(HttpClient client, string email, string password)
    {
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Json);
        return body.GetProperty("accessToken").GetString()!;
    }

    public static async Task<(HttpClient Client, Guid TeamId, Guid ProductId, Guid AccountId)> SeedListingContextAsync(
        CustomWebAppFactory factory)
    {
        Guid teamId;
        Guid productId;
        Guid accountId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var protector = scope.ServiceProvider.GetRequiredService<ITokenProtector>();
            var team = db.Teams.First();
            teamId = team.Id;
            var product = new Product
            {
                Id = Guid.NewGuid(),
                TeamId = team.Id,
                Sku = $"SKU{Guid.NewGuid():N}"[..12].ToUpperInvariant(),
                Title = "Acme Steel Widget",
                Description = "A steel widget for daily use.",
                SalePrice = 19.99m,
                Currency = "USD",
                Quantity = 3,
                Status = ProductStatus.Ready,
                HasUserEdits = true
            };
            product.Images.Add(new ProductImage
            {
                Id = Guid.NewGuid(),
                ProductId = product.Id,
                Url = "https://example.com/widget.jpg",
                SortOrder = 0
            });
            product.Aspects.Add(new ProductAspect { Id = Guid.NewGuid(), ProductId = product.Id, Name = "Brand", Value = "Acme" });
            product.Aspects.Add(new ProductAspect { Id = Guid.NewGuid(), ProductId = product.Id, Name = "Type", Value = "Widget" });
            db.Products.Add(product);

            var account = new EbayAccount
            {
                Id = Guid.NewGuid(),
                TeamId = team.Id,
                Environment = "Sandbox",
                EbayUserId = $"seller-{Guid.NewGuid():N}"[..18],
                Username = "sandbox_seller",
                StoreName = "Sandbox Store",
                EncryptedAccessToken = protector.Protect("fake-access-token"),
                EncryptedRefreshToken = protector.Protect("fake-refresh-token"),
                AccessTokenExpiresAt = DateTimeOffset.UtcNow.AddHours(2),
                Status = EbayAccountStatus.Active,
                ConnectedAt = DateTimeOffset.UtcNow
            };
            db.EbayAccounts.Add(account);
            await db.SaveChangesAsync();
            productId = product.Id;
            accountId = account.Id;
        }

        var client = factory.CreateClient();
        var token = await LoginAsync(client, CustomWebAppFactory.AdminEmail, CustomWebAppFactory.AdminPassword);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return (client, teamId, productId, accountId);
    }

    public static async Task<Guid> CreateDraftAsync(HttpClient client, Guid productId, Guid accountId, string? sku = null)
    {
        var response = await client.PostAsJsonAsync("/api/listings", new
        {
            productId,
            ebayAccountId = accountId,
            marketplaceId = "EBAY_US",
            categoryId = "1234",
            sku,
            quantity = 2,
            price = 21.50m,
            currency = "USD",
            itemLocation = "Austin, TX",
            merchantLocationKey = "default",
            fulfillmentPolicyId = "ful-1",
            paymentPolicyId = "pay-1",
            returnPolicyId = "ret-1"
        });
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(body);
        }

        using var doc = JsonDocument.Parse(body);
        return doc.RootElement.GetProperty("id").GetGuid();
    }

    public static async Task RunPublishJobAsync(CustomWebAppFactory factory, Guid listingId)
    {
        using var scope = factory.Services.CreateScope();
        var job = scope.ServiceProvider.GetRequiredService<ListingPublishJob>();
        await job.Execute(listingId);
    }
}

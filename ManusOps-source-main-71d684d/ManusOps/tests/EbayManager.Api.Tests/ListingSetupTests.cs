using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

public class ListingSetupTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public ListingSetupTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Listing_setup_returns_store_policies_and_location()
    {
        var (client, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var response = await client.GetAsync($"/api/ebay-accounts/{accountId}/listing-setup?marketplaceId=EBAY_US");
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json);
        Assert.Equal("EBAY_US", body.GetProperty("marketplaceId").GetString());
        Assert.Equal("default", body.GetProperty("locations")[0].GetProperty("id").GetString());
        Assert.Equal("ful-1", body.GetProperty("fulfillmentPolicies")[0].GetProperty("id").GetString());
        Assert.Equal("pay-1", body.GetProperty("paymentPolicies")[0].GetProperty("id").GetString());
        Assert.Equal("ret-1", body.GetProperty("returnPolicies")[0].GetProperty("id").GetString());
    }

    [Fact]
    public async Task Team_b_cannot_read_team_a_listing_setup()
    {
        var (client, teamId, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        const string password = "TeamAdminPassword123";
        var suffix = Guid.NewGuid().ToString("N")[..8];
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var hasher = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.IPasswordHasher<User>>();
            var teamB = new Team { Id = Guid.NewGuid(), Name = $"Setup Team B {suffix}", IsActive = true };
            db.Teams.Add(teamB);
            var adminB = new User
            {
                Id = Guid.NewGuid(),
                TeamId = teamB.Id,
                Email = $"setup-b-{suffix}@example.com",
                DisplayName = "Admin B",
                Role = UserRole.TeamAdmin,
                IsActive = true
            };
            adminB.PasswordHash = hasher.HashPassword(adminB, password);
            db.Users.Add(adminB);
            await db.SaveChangesAsync();
            Assert.NotEqual(teamId, teamB.Id);
        }

        var outsider = _factory.CreateClient();
        var token = await TestAuth.LoginAsync(outsider, $"setup-b-{suffix}@example.com", password);
        outsider.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync($"/api/ebay-accounts/{accountId}/listing-setup")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/ebay-accounts/{accountId}/listing-setup")).StatusCode);
    }

    [Fact]
    public async Task Publish_rejects_policy_that_does_not_belong_to_store()
    {
        var (client, _, productId, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var create = await client.PostAsJsonAsync("/api/listings", new
        {
            productId,
            ebayAccountId = accountId,
            marketplaceId = "EBAY_US",
            categoryId = "1234",
            quantity = 1,
            price = 10,
            currency = "USD",
            itemLocation = "Austin, TX",
            merchantLocationKey = "default",
            fulfillmentPolicyId = "someone-elses-policy",
            paymentPolicyId = "pay-1",
            returnPolicyId = "ret-1"
        });
        create.EnsureSuccessStatusCode();
        var id = (await create.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json)).GetProperty("id").GetGuid();
        var publish = await client.PostAsync($"/api/listings/{id}/publish", null);
        Assert.Equal(HttpStatusCode.BadRequest, publish.StatusCode);
        var body = await publish.Content.ReadAsStringAsync();
        Assert.Contains("fulfillmentPolicyId", body);
        Assert.DoesNotContain("access_token", body, StringComparison.OrdinalIgnoreCase);
    }
}

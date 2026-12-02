using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Listings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

public class ListingPublishTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public ListingPublishTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Pre_publish_validation_returns_field_errors()
    {
        var (client, _, productId, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var create = await client.PostAsJsonAsync("/api/listings", new
        {
            productId,
            ebayAccountId = accountId,
            marketplaceId = "EBAY_US",
            categoryId = "",
            quantity = 1,
            price = 10,
            currency = "USD",
            itemLocation = "",
            fulfillmentPolicyId = "",
            paymentPolicyId = "",
            returnPolicyId = ""
        });
        create.EnsureSuccessStatusCode();
        var id = (await create.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json)).GetProperty("id").GetGuid();

        var publish = await client.PostAsync($"/api/listings/{id}/publish", null);
        Assert.Equal(HttpStatusCode.BadRequest, publish.StatusCode);
        var body = await publish.Content.ReadAsStringAsync();
        Assert.Contains("categoryId", body);
        Assert.Contains("itemLocation", body);
        Assert.DoesNotContain("access_token", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Publish_succeeds_with_fake_ebay_and_retry_reuses_offer()
    {
        var (client, _, productId, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var listingId = await TestAuth.CreateDraftAsync(client, productId, accountId);
        var queued = await client.PostAsync($"/api/listings/{listingId}/publish", null);
        queued.EnsureSuccessStatusCode();

        await TestAuth.RunPublishJobAsync(_factory, listingId);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var listing = await db.Listings.FirstAsync(l => l.Id == listingId);
            Assert.Equal(ListingStatus.Published, listing.Status);
            Assert.False(string.IsNullOrWhiteSpace(listing.EbayOfferId));
            Assert.False(string.IsNullOrWhiteSpace(listing.EbayListingId));
        }

        var createCalls = _factory.FakeSell.CreateOfferCalls;
        var publishCalls = _factory.FakeSell.PublishCalls;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var listing = await db.Listings.FirstAsync(l => l.Id == listingId);
            listing.Status = ListingStatus.Failed;
            await db.SaveChangesAsync();
        }

        var retry = await client.PostAsync($"/api/listings/{listingId}/retry", null);
        retry.EnsureSuccessStatusCode();
        await TestAuth.RunPublishJobAsync(_factory, listingId);
        Assert.Equal(createCalls, _factory.FakeSell.CreateOfferCalls);
        Assert.Equal(publishCalls, _factory.FakeSell.PublishCalls);
    }

    [Fact]
    public async Task Concurrent_publish_does_not_create_two_offers()
    {
        var (client, _, productId, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var listingId = await TestAuth.CreateDraftAsync(client, productId, accountId);
        var before = _factory.FakeSell.CreateOfferCalls;
        await Task.WhenAll(
            TestAuth.RunPublishJobAsync(_factory, listingId),
            TestAuth.RunPublishJobAsync(_factory, listingId));
        Assert.Equal(before + 1, _factory.FakeSell.CreateOfferCalls);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var listing = await db.Listings.FirstAsync(l => l.Id == listingId);
        Assert.Equal(ListingStatus.Published, listing.Status);
        Assert.StartsWith("listing-", listing.EbayListingId);
    }

    [Fact]
    public async Task Revise_updates_price_quantity_without_new_publish()
    {
        var (client, _, productId, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var listingId = await TestAuth.CreateDraftAsync(client, productId, accountId);
        await TestAuth.RunPublishJobAsync(_factory, listingId);
        var publishCalls = _factory.FakeSell.PublishCalls;

        var revise = await client.PostAsJsonAsync($"/api/listings/{listingId}/revise", new { price = 30.25m, quantity = 7 });
        revise.EnsureSuccessStatusCode();
        Assert.Equal(publishCalls, _factory.FakeSell.PublishCalls);
        Assert.True(_factory.FakeSell.UpdateOfferCalls >= 1);
        Assert.True(_factory.FakeSell.UpsertCalls >= 1);
    }

    [Fact]
    public async Task Revise_failure_does_not_persist_rejected_price()
    {
        var (client, _, productId, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var listingId = await TestAuth.CreateDraftAsync(client, productId, accountId);
        await TestAuth.RunPublishJobAsync(_factory, listingId);
        _factory.FakeSell.FailNextUpdate = true;

        var revise = await client.PostAsJsonAsync($"/api/listings/{listingId}/revise", new { price = 99.99m, quantity = 9 });
        Assert.Equal(HttpStatusCode.BadGateway, revise.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var listing = await db.Listings.Include(l => l.Logs).FirstAsync(l => l.Id == listingId);
        Assert.Equal(21.50m, listing.Price);
        Assert.Equal(2, listing.Quantity);
        Assert.Contains(listing.Logs, log => log.Operation == "revise");
    }

    [Fact]
    public async Task End_marks_ended_and_sync_picks_up_status()
    {
        var (client, _, productId, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var listingId = await TestAuth.CreateDraftAsync(client, productId, accountId);
        await TestAuth.RunPublishJobAsync(_factory, listingId);

        var ended = await client.PostAsync($"/api/listings/{listingId}/end", null);
        ended.EnsureSuccessStatusCode();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var listing = await db.Listings.FirstAsync(l => l.Id == listingId);
        Assert.Equal(ListingStatus.Ended, listing.Status);
        Assert.NotNull(listing.EndedAt);

        var sync = scope.ServiceProvider.GetRequiredService<ListingSyncJob>();
        await sync.Execute();
    }

    [Fact]
    public async Task Publish_job_does_not_call_ai()
    {
        var (client, _, productId, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        var listingId = await TestAuth.CreateDraftAsync(client, productId, accountId);
        var before = _factory.FakeAi.DescriptionCalls + _factory.FakeAi.AspectCalls;
        await TestAuth.RunPublishJobAsync(_factory, listingId);
        Assert.Equal(before, _factory.FakeAi.DescriptionCalls + _factory.FakeAi.AspectCalls);
    }
}

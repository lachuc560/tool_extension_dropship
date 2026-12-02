using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.EbayAccounts;
using EbayManager.Api.Integrations.Ebay;
using Hangfire;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Listings;

/// <summary>Mỗi listing một scope riêng; khoá chống chạy chồng vì mỗi lượt có thể vượt cron 15 phút.</summary>
public class ListingSyncJob
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<ListingSyncJob> _logger;

    public ListingSyncJob(IServiceScopeFactory scopes, ILogger<ListingSyncJob> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    [AutomaticRetry(Attempts = 0)]
    [DisableConcurrentExecution(60 * 20)]
    public async Task Execute()
    {
        List<Guid> listingIds;
        using (var listScope = _scopes.CreateScope())
        {
            var db = listScope.ServiceProvider.GetRequiredService<AppDbContext>();
            listingIds = await db.Listings
                .Where(l => l.Status == ListingStatus.Published && l.EbayOfferId != null)
                .Select(l => l.Id)
                .ToListAsync();
        }

        foreach (var listingId in listingIds)
        {
            try
            {
                using var scope = _scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var ebay = scope.ServiceProvider.GetRequiredService<IEbaySellClient>();
                var accounts = scope.ServiceProvider.GetRequiredService<EbayAccountService>();
                var listings = scope.ServiceProvider.GetRequiredService<ListingService>();
                var listing = await db.Listings
                    .Include(l => l.EbayAccount)
                    .Include(l => l.Product).ThenInclude(p => p.Images)
                    .FirstOrDefaultAsync(l => l.Id == listingId);
                if (listing is null || listing.Status != ListingStatus.Published || listing.EbayOfferId is null)
                {
                    continue;
                }

                var token = await accounts.GetValidAccessTokenAsync(listing.EbayAccount, CancellationToken.None);
                var offer = await ebay.GetOfferAsync(token, listing.EbayOfferId, CancellationToken.None);
                if (!string.IsNullOrWhiteSpace(offer.ListingId))
                {
                    listing.EbayListingId = offer.ListingId;
                }

                if (string.Equals(offer.Status, "ENDED", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(offer.Status, "WITHDRAWN", StringComparison.OrdinalIgnoreCase))
                {
                    listing.Status = ListingStatus.Ended;
                    listing.EndedAt ??= DateTimeOffset.UtcNow;
                }

                listing.LastSyncedAt = DateTimeOffset.UtcNow;
                listing.LastError = null;
                listing.EbayAccount.LastSyncedAt = DateTimeOffset.UtcNow;
                await db.SaveChangesAsync();
                await listings.NotifyAsync(listing, CancellationToken.None);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Sync listing {Id} failed", listingId);
                try
                {
                    using var failScope = _scopes.CreateScope();
                    var db = failScope.ServiceProvider.GetRequiredService<AppDbContext>();
                    var listing = await db.Listings.FirstOrDefaultAsync(l => l.Id == listingId);
                    if (listing is not null)
                    {
                        listing.LastError = "Đồng bộ listing thất bại. Sẽ thử lại sau.";
                        await db.SaveChangesAsync();
                    }
                }
                catch (Exception inner)
                {
                    _logger.LogError(inner, "Could not record listing sync failure for {Id}", listingId);
                }
            }
        }
    }
}

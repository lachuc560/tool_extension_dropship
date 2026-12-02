using EbayManager.Api.Common.Errors;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.EbayAccounts;
using EbayManager.Api.Integrations.Ebay;
using Hangfire;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Listings;

public class ListingPublishJob
{
    private readonly AppDbContext _db;
    private readonly ListingService _listings;
    private readonly IEbaySellClient _ebay;
    private readonly EbayAccountService _accounts;
    private readonly ILogger<ListingPublishJob> _logger;

    public ListingPublishJob(
        AppDbContext db,
        ListingService listings,
        IEbaySellClient ebay,
        EbayAccountService accounts,
        ILogger<ListingPublishJob> logger)
    {
        _db = db;
        _listings = listings;
        _ebay = ebay;
        _accounts = accounts;
        _logger = logger;
    }

    [AutomaticRetry(Attempts = 3, DelaysInSeconds = [15, 45, 120])]
    [DisableConcurrentExecution(60 * 10)]
    public async Task Execute(Guid listingId)
    {
        var listing = await _db.Listings
            .Include(l => l.Product).ThenInclude(p => p.Images)
            .Include(l => l.Product).ThenInclude(p => p.Aspects)
            .Include(l => l.EbayAccount)
            .FirstOrDefaultAsync(l => l.Id == listingId);
        if (listing is null)
        {
            return;
        }

        if (listing.Status is ListingStatus.Published or ListingStatus.Ended)
        {
            return;
        }

        listing.Status = ListingStatus.Publishing;
        listing.AttemptCount += 1;
        listing.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync();
        await _listings.NotifyAsync(listing, CancellationToken.None);

        var started = DateTimeOffset.UtcNow;
        try
        {
            await _listings.ValidateForPublishAsync(listing, CancellationToken.None);
            var token = await _accounts.GetValidAccessTokenAsync(listing.EbayAccount, CancellationToken.None);
            var productVariants = await _db.ProductVariants.AsNoTracking()
                .Where(v => v.ProductId == listing.ProductId)
                .OrderBy(v => v.SortOrder).ThenBy(v => v.Sku)
                .ToListAsync();
            var multiPlan = _listings.TryBuildMultiVariationPlan(listing, productVariants);

            if (multiPlan is not null)
            {
                string? firstOfferId = null;
                foreach (var unit in multiPlan.Items)
                {
                    await _ebay.UpsertInventoryItemAsync(token, unit.Inventory, CancellationToken.None);
                    var existingOffer = await _ebay.FindOfferBySkuAsync(token, unit.Offer.Sku, unit.Offer.MarketplaceId, CancellationToken.None);
                    if (existingOffer is null)
                    {
                        var created = await _ebay.CreateOfferAsync(token, unit.Offer, CancellationToken.None);
                        firstOfferId ??= created.OfferId;
                    }
                    else
                    {
                        await _ebay.UpdateOfferAsync(token, existingOffer.OfferId, unit.Offer, CancellationToken.None);
                        firstOfferId ??= existingOffer.OfferId;
                    }
                }
                _db.ListingOperationLogs.Add(ListingService.Log(
                    listing, "inventory.variants.upsert", started, 200, null,
                    $"Upserted {multiPlan.Items.Count} variant inventory items and offers."));

                await _ebay.UpsertInventoryItemGroupAsync(token, multiPlan.Group, CancellationToken.None);
                _db.ListingOperationLogs.Add(ListingService.Log(
                    listing, "inventory.group.upsert", DateTimeOffset.UtcNow, 200, null,
                    $"Upserted inventory item group ({multiPlan.Group.InventoryItemGroupKey})."));

                var publishedGroup = await _ebay.PublishByInventoryItemGroupAsync(
                    token, multiPlan.Group.InventoryItemGroupKey, listing.MarketplaceId, CancellationToken.None);
                listing.EbayOfferId = firstOfferId;
                listing.EbayListingId = publishedGroup.ListingId;
                _db.ListingOperationLogs.Add(ListingService.Log(
                    listing, "offer.group.publish", DateTimeOffset.UtcNow, 200, null,
                    "Published multi-variation inventory item group."));
            }
            else
            {
                await _ebay.UpsertInventoryItemAsync(token, _listings.ToInventory(listing), CancellationToken.None);
                _db.ListingOperationLogs.Add(ListingService.Log(listing, "inventory.upsert", started, 200, null, "Upsert inventory item."));

                EbayOffer? offer = null;
                if (!string.IsNullOrWhiteSpace(listing.EbayOfferId))
                {
                    offer = await _ebay.GetOfferAsync(token, listing.EbayOfferId, CancellationToken.None);
                }

                offer ??= await _ebay.FindOfferBySkuAsync(token, listing.Sku, listing.MarketplaceId, CancellationToken.None);
                if (offer is null)
                {
                    offer = await _ebay.CreateOfferAsync(token, _listings.ToOffer(listing), CancellationToken.None);
                    _db.ListingOperationLogs.Add(ListingService.Log(listing, "offer.create", DateTimeOffset.UtcNow, 200, null, "Created offer."));
                }
                else
                {
                    await _ebay.UpdateOfferAsync(token, offer.OfferId, _listings.ToOffer(listing), CancellationToken.None);
                    _db.ListingOperationLogs.Add(ListingService.Log(listing, "offer.update", DateTimeOffset.UtcNow, 200, null, "Updated existing offer."));
                }

                listing.EbayOfferId = offer.OfferId;
                if (string.Equals(offer.Status, "PUBLISHED", StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(offer.ListingId))
                {
                    listing.EbayListingId = offer.ListingId;
                }
                else
                {
                    var published = await _ebay.PublishOfferAsync(token, offer.OfferId, CancellationToken.None);
                    listing.EbayListingId = published.ListingId;
                    _db.ListingOperationLogs.Add(ListingService.Log(listing, "offer.publish", DateTimeOffset.UtcNow, 200, null, "Published offer."));
                }
            }

            listing.Status = ListingStatus.Published;
            listing.PublishedAt = DateTimeOffset.UtcNow;
            listing.LastError = null;
            listing.LastErrorRetryable = false;
            listing.LastSyncedAt = DateTimeOffset.UtcNow;
            listing.UpdatedAt = DateTimeOffset.UtcNow;
            await _db.SaveChangesAsync();
            await _listings.NotifyAsync(listing, CancellationToken.None);
        }
        catch (EbaySellException ex)
        {
            await FailAsync(listing, started, ex);
            if (ex.IsTransient)
            {
                throw;
            }
        }
        catch (AppException ex)
        {
            // Giữ lý do cụ thể (thiếu policy, store cần reconnect, eBay tạm lỗi) thay vì thông báo chung.
            var detail = ex.FieldErrors is { Count: > 0 }
                ? $"{ex.Message} {string.Join(" ", ex.FieldErrors.Select(pair => $"{pair.Key}: {string.Join("; ", pair.Value)}"))}"
                : ex.Message;
            var transient = ex.ErrorCode == EbayAccountService.EbayTemporarilyUnavailable;
            _logger.LogWarning("Publish listing {Id} rejected: {Code}", listing.Id, ex.ErrorCode);
            listing.Status = ListingStatus.Failed;
            listing.LastError = detail.Length > 500 ? detail[..500] : detail;
            listing.LastErrorCode = ex.ErrorCode.Length > 40 ? ex.ErrorCode[..40] : ex.ErrorCode;
            listing.LastErrorRetryable = transient;
            listing.UpdatedAt = DateTimeOffset.UtcNow;
            _db.ListingOperationLogs.Add(ListingService.Log(listing, "publish", started, ex.StatusCode, null, listing.LastError));
            await _db.SaveChangesAsync();
            await _listings.NotifyAsync(listing, CancellationToken.None);
            if (transient)
            {
                throw;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Publish listing {Id} failed", listing.Id);
            listing.Status = ListingStatus.Failed;
            listing.LastError = "Không đăng được listing. Kiểm tra dữ liệu rồi bấm Retry.";
            listing.LastErrorRetryable = false;
            listing.UpdatedAt = DateTimeOffset.UtcNow;
            _db.ListingOperationLogs.Add(ListingService.Log(listing, "publish", started, 500, null, listing.LastError));
            await _db.SaveChangesAsync();
            await _listings.NotifyAsync(listing, CancellationToken.None);
        }
    }

    private async Task FailAsync(Listing listing, DateTimeOffset started, EbaySellException ex)
    {
        listing.Status = ListingStatus.Failed;
        listing.LastError = ex.Message;
        listing.LastErrorCode = ex.ErrorId;
        listing.LastErrorRetryable = ex.IsTransient;
        listing.UpdatedAt = DateTimeOffset.UtcNow;
        _db.ListingOperationLogs.Add(ListingService.Log(listing, "publish", started, ex.HttpStatus, ex, ex.Message));
        await _db.SaveChangesAsync();
        await _listings.NotifyAsync(listing, CancellationToken.None);
    }
}

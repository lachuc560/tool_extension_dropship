using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Search;

public record GlobalSearchResultDto(string Key, string Label, string Meta, string To, string Kind);

[ApiController]
[Route("api/search")]
[Authorize]
public class GlobalSearchController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly CurrentUserService _currentUser;

    public GlobalSearchController(AppDbContext db, CurrentUserService currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<GlobalSearchResultDto>>> Search(
        [FromQuery] string? q,
        [FromQuery] int take = 20,
        CancellationToken cancellationToken = default)
    {
        var needle = q?.Trim().ToLowerInvariant() ?? string.Empty;
        if (needle.Length < 2)
        {
            return Ok(Array.Empty<GlobalSearchResultDto>());
        }

        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        var perKind = Math.Clamp(take, 5, 25) >= 20 ? 5 : 3;

        var storesQuery = VisibleStores(actor).AsNoTracking().Where(store =>
            (store.DisplayName != null && store.DisplayName.ToLower().Contains(needle))
            || (store.StoreName != null && store.StoreName.ToLower().Contains(needle))
            || (store.Username != null && store.Username.ToLower().Contains(needle))
            || store.EbayUserId.ToLower().Contains(needle));
        var stores = await storesQuery.OrderBy(store => store.DisplayName ?? store.StoreName ?? store.Username)
            .Take(perKind)
            .Select(store => new GlobalSearchResultDto(
                $"store-{store.Id}",
                store.DisplayName ?? store.StoreName ?? store.Username ?? store.EbayUserId,
                $"Cửa hàng · {store.Status}",
                $"/ebay-accounts?shopId={store.Id}",
                "store"))
            .ToListAsync(cancellationToken);

        var orders = await VisibleOrders(actor).AsNoTracking()
            .Where(order => order.EbayOrderId.ToLower().Contains(needle)
                || (order.BuyerUsername != null && order.BuyerUsername.ToLower().Contains(needle))
                || order.Lines.Any(line =>
                    (line.Sku != null && line.Sku.ToLower().Contains(needle))
                    || (line.TrackingNumber != null && line.TrackingNumber.ToLower().Contains(needle))))
            .OrderByDescending(order => order.OrderDate)
            .Take(perKind)
            .Select(order => new GlobalSearchResultDto(
                $"order-{order.Id}",
                $"Đơn #{order.EbayOrderId}",
                order.BuyerUsername ?? "Khách hàng",
                $"/orders/{order.Id}",
                "order"))
            .ToListAsync(cancellationToken);

        var products = await VisibleProducts(actor).AsNoTracking()
            .Where(product => product.Title.ToLower().Contains(needle) || product.Sku.ToLower().Contains(needle))
            .OrderByDescending(product => product.UpdatedAt)
            .Take(perKind)
            .Select(product => new GlobalSearchResultDto(
                $"product-{product.Id}",
                product.Title,
                $"SKU {product.Sku}",
                $"/{(product.Channel == CatalogChannel.Pod ? "pod" : "dropship")}/products/{product.Id}",
                "product"))
            .ToListAsync(cancellationToken);

        var listings = await VisibleListings(actor).AsNoTracking()
            .Where(listing => listing.Sku.ToLower().Contains(needle)
                || (listing.EbayListingId != null && listing.EbayListingId.ToLower().Contains(needle))
                || listing.Product.Title.ToLower().Contains(needle))
            .OrderByDescending(listing => listing.UpdatedAt)
            .Take(perKind)
            .Select(listing => new GlobalSearchResultDto(
                $"listing-{listing.Id}",
                listing.Product.Title,
                $"Listing · {listing.Status}",
                $"/{(listing.Channel == CatalogChannel.Pod ? "pod" : "dropship")}/listings/{listing.Id}",
                "listing"))
            .ToListAsync(cancellationToken);

        var sources = await VisibleSources(actor).AsNoTracking()
            .Where(source => source.Title.ToLower().Contains(needle)
                || source.SourceProductId.ToLower().Contains(needle)
                || source.Source.ToLower().Contains(needle))
            .OrderByDescending(source => source.UpdatedAt)
            .Take(perKind)
            .Select(source => new GlobalSearchResultDto(
                $"source-{source.Id}",
                source.Title,
                $"Nguồn {source.Source}",
                $"/{(source.Channel == CatalogChannel.Pod ? "pod" : "dropship")}/source-products/{source.Id}",
                "source"))
            .ToListAsync(cancellationToken);

        return Ok(stores.Concat(orders).Concat(products).Concat(listings).Concat(sources)
            .Take(Math.Clamp(take, 1, 25))
            .ToList());
    }

    private IQueryable<EbayAccount> VisibleStores(User actor)
    {
        var query = _db.EbayAccounts.AsQueryable();
        if (actor.Role == UserRole.SystemAdmin) return query;
        if (actor.Role is UserRole.TeamAdmin or UserRole.Accountant)
        {
            return actor.TeamId is Guid teamId ? query.Where(store => store.TeamId == teamId) : query.Where(_ => false);
        }

        return query.Where(store => store.Assignments.Any(assignment => assignment.UserId == actor.Id));
    }

    private IQueryable<EbayOrder> VisibleOrders(User actor)
    {
        var query = _db.EbayOrders.AsQueryable();
        if (actor.Role == UserRole.SystemAdmin) return query;
        if (actor.Role is UserRole.TeamAdmin or UserRole.Accountant)
        {
            return actor.TeamId is Guid teamId ? query.Where(order => order.TeamId == teamId) : query.Where(_ => false);
        }

        return query.Where(order => order.EbayAccount.Assignments.Any(assignment => assignment.UserId == actor.Id));
    }

    private IQueryable<Product> VisibleProducts(User actor)
    {
        var query = _db.Products.AsQueryable();
        return actor.Role == UserRole.SystemAdmin
            ? query
            : actor.TeamId is Guid teamId ? query.Where(product => product.TeamId == teamId) : query.Where(_ => false);
    }

    private IQueryable<Listing> VisibleListings(User actor)
    {
        var query = _db.Listings.AsQueryable();
        if (actor.Role == UserRole.SystemAdmin) return query;
        if (actor.Role is UserRole.TeamAdmin or UserRole.Accountant)
        {
            return actor.TeamId is Guid teamId ? query.Where(listing => listing.TeamId == teamId) : query.Where(_ => false);
        }

        return query.Where(listing => listing.EbayAccount.Assignments.Any(assignment => assignment.UserId == actor.Id));
    }

    private IQueryable<SourceProduct> VisibleSources(User actor)
    {
        var query = _db.SourceProducts.AsQueryable();
        return actor.Role == UserRole.SystemAdmin
            ? query
            : actor.TeamId is Guid teamId ? query.Where(source => source.TeamId == teamId) : query.Where(_ => false);
    }
}

using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Tests;

public class SellerVisibilitySqlTests
{
    [Fact]
    public void Postgres_translates_seller_filters_through_private_parent_records()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=translation_only").Options;
        using var db = new AppDbContext(options);
        db.RestrictToActor(new User { Id = Guid.NewGuid(), TeamId = Guid.NewGuid(), Role = UserRole.Employee });

        // Select only the primary key: referenced owner tables/columns must come from the authorization predicates.
        var products = db.Products.Select(p => p.Id).ToQueryString();
        var orders = db.EbayOrderLines.Select(l => l.Id).ToQueryString();
        var listings = db.ListingOperationLogs.Select(l => l.Id).ToQueryString();
        var inbox = db.InboxMessages.Select(m => m.Id).ToQueryString();

        Assert.Contains("\"AssigneeUserId\"", products);
        Assert.Contains("\"ImportedByUserId\"", products);
        Assert.Contains("\"EbayOrders\"", orders);
        Assert.Contains("\"CreatedByUserId\"", listings);
        Assert.Contains("\"Products\"", listings);
        Assert.Contains("\"Conversations\"", inbox);
        foreach (var sql in new[] { orders, listings, inbox })
        {
            Assert.Contains("\"EbayAccountAssignments\"", sql);
            Assert.Contains("NOT EXISTS", sql);
            Assert.Contains("\"TeamId\"", sql);
        }
    }
}

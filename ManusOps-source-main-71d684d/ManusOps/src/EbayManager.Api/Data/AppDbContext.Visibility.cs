using EbayManager.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Data;

public partial class AppDbContext
{
    // Each request has its own context. System jobs have no interactive actor.
    private bool TeamRestricted { get; set; }
    private bool SellerRestricted { get; set; }
    private Guid ActorId { get; set; }
    private Guid? ActorTeamId { get; set; }

    public void RestrictToActor(User actor)
    {
        TeamRestricted = actor.Role != UserRole.SystemAdmin;
        SellerRestricted = actor.Role == UserRole.Employee;
        ActorId = actor.Id;
        ActorTeamId = actor.TeamId;
    }

    private void ConfigureAccountVisibility(ModelBuilder model)
    {
        model.Entity<SourceProduct>().HasQueryFilter(s =>
            !TeamRestricted || s.TeamId == ActorTeamId && (!SellerRestricted || s.ImportedByUserId == ActorId));
        model.Entity<Product>().HasQueryFilter(p =>
            !TeamRestricted || p.TeamId == ActorTeamId && (!SellerRestricted || p.AssigneeUserId == ActorId ||
                p.AssigneeUserId == null && SourceProducts.Any(s => s.Id == p.SourceProductId && s.ImportedByUserId == ActorId)));
        model.Entity<ProductImage>().HasQueryFilter(i => !TeamRestricted || Products.Any(p => p.Id == i.ProductId));
        model.Entity<ProductAspect>().HasQueryFilter(a => !TeamRestricted || Products.Any(p => p.Id == a.ProductId));
        model.Entity<ProductVariant>().HasQueryFilter(v => !TeamRestricted || Products.Any(p => p.Id == v.ProductId));
        model.Entity<ProductBulkJob>().HasQueryFilter(j =>
            !TeamRestricted || j.TeamId == ActorTeamId && (!SellerRestricted || j.RequestedByUserId == ActorId));
        model.Entity<ListingTemplate>().HasQueryFilter(t =>
            !TeamRestricted || t.TeamId == ActorTeamId && (!SellerRestricted || t.CreatedByUserId == ActorId));
        model.Entity<Macro>().HasQueryFilter(m =>
            !TeamRestricted || m.TeamId == ActorTeamId && (!SellerRestricted || m.CreatedByUserId == ActorId));
        model.Entity<WorkTask>().HasQueryFilter(t =>
            !TeamRestricted || t.TeamId == ActorTeamId && (!SellerRestricted || (t.AssigneeUserId ?? t.CreatedByUserId) == ActorId));

        // An old store with multiple assignments cannot be attributed to one seller.
        model.Entity<EbayAccount>().HasQueryFilter(a => !TeamRestricted || a.TeamId == ActorTeamId &&
            (!SellerRestricted || a.Assignments.Any(x => x.UserId == ActorId) && !a.Assignments.Any(x => x.UserId != ActorId)));
        model.Entity<Listing>().HasQueryFilter(l =>
            !TeamRestricted || l.TeamId == ActorTeamId && (!SellerRestricted || l.CreatedByUserId == ActorId &&
                EbayAccounts.Any(a => a.Id == l.EbayAccountId) && Products.Any(p => p.Id == l.ProductId)));
        model.Entity<ListingOperationLog>().HasQueryFilter(l => !TeamRestricted || Listings.Any(x => x.Id == l.ListingId));
        model.Entity<EbayOrder>().HasQueryFilter(o => !TeamRestricted || o.TeamId == ActorTeamId &&
            (!SellerRestricted || (o.AssigneeUserId == null || o.AssigneeUserId == ActorId) && EbayAccounts.Any(a => a.Id == o.EbayAccountId)));
        model.Entity<Conversation>().HasQueryFilter(c => !TeamRestricted || c.TeamId == ActorTeamId &&
            (!SellerRestricted || (c.AssigneeUserId == null || c.AssigneeUserId == ActorId) && EbayAccounts.Any(a => a.Id == c.EbayAccountId)));
        model.Entity<InboxMessage>().HasQueryFilter(m => !TeamRestricted || Conversations.Any(c => c.Id == m.ConversationId));
        model.Entity<EbayOrderLine>().HasQueryFilter(l => !TeamRestricted || EbayOrders.Any(o => o.Id == l.OrderId));
        model.Entity<OrderFinance>().HasQueryFilter(f => !TeamRestricted || EbayOrders.Any(o => o.Id == f.OrderId));
        model.Entity<CogsEntry>().HasQueryFilter(c => !TeamRestricted || c.TeamId == ActorTeamId && (!SellerRestricted || Products.Any(p => p.Id == c.ProductId)));
        model.Entity<SyncCheckpoint>().HasQueryFilter(c => !TeamRestricted || EbayAccounts.Any(a => a.Id == c.EbayAccountId));
        model.Entity<Payout>().HasQueryFilter(p => !TeamRestricted || p.TeamId == ActorTeamId && (!SellerRestricted || EbayAccounts.Any(a => a.Id == p.EbayAccountId)));
        model.Entity<SettlementTransaction>().HasQueryFilter(t => !TeamRestricted || t.TeamId == ActorTeamId && (!SellerRestricted || EbayAccounts.Any(a => a.Id == t.EbayAccountId)));
    }
}

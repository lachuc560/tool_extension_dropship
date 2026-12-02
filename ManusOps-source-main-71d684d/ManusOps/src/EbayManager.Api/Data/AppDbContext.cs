using EbayManager.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Data;

public partial class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();
    public DbSet<Team> Teams => Set<Team>();
    public DbSet<TeamPricingSetting> TeamPricingSettings => Set<TeamPricingSetting>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<EbayAccount> EbayAccounts => Set<EbayAccount>();
    public DbSet<EbayAccountAssignment> EbayAccountAssignments => Set<EbayAccountAssignment>();
    public DbSet<UserApiKey> UserApiKeys => Set<UserApiKey>();
    public DbSet<SourceProduct> SourceProducts => Set<SourceProduct>();
    public DbSet<ListingTemplate> ListingTemplates => Set<ListingTemplate>();
    public DbSet<EbayCsvWorkspace> EbayCsvWorkspaces => Set<EbayCsvWorkspace>();
    public DbSet<EbayCsvProduct> EbayCsvProducts => Set<EbayCsvProduct>();
    public DbSet<ProductBulkJob> ProductBulkJobs => Set<ProductBulkJob>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductImage> ProductImages => Set<ProductImage>();
    public DbSet<ProductAspect> ProductAspects => Set<ProductAspect>();
    public DbSet<EbayCategoryAspectCache> EbayCategoryAspectCache => Set<EbayCategoryAspectCache>();
    public DbSet<ProductVariant> ProductVariants => Set<ProductVariant>();
    public DbSet<Listing> Listings => Set<Listing>();
    public DbSet<ListingOperationLog> ListingOperationLogs => Set<ListingOperationLog>();
    public DbSet<EbayOrder> EbayOrders => Set<EbayOrder>();
    public DbSet<EbayOrderLine> EbayOrderLines => Set<EbayOrderLine>();
    public DbSet<OrderFinance> OrderFinances => Set<OrderFinance>();
    public DbSet<CogsEntry> CogsEntries => Set<CogsEntry>();
    public DbSet<WorkTask> WorkTasks => Set<WorkTask>();
    public DbSet<AlertRule> AlertRules => Set<AlertRule>();
    public DbSet<AlertDelivery> AlertDeliveries => Set<AlertDelivery>();
    public DbSet<AlertReadReceipt> AlertReadReceipts => Set<AlertReadReceipt>();
    public DbSet<SyncCheckpoint> SyncCheckpoints => Set<SyncCheckpoint>();
    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<InboxMessage> InboxMessages => Set<InboxMessage>();
    public DbSet<Macro> Macros => Set<Macro>();
    public DbSet<WebhookEvent> WebhookEvents => Set<WebhookEvent>();
    public DbSet<Payout> Payouts => Set<Payout>();
    public DbSet<SettlementTransaction> SettlementTransactions => Set<SettlementTransaction>();
    public DbSet<ZikConnection> ZikConnections => Set<ZikConnection>();
    public DbSet<AiStudioSettings> AiStudioSettings => Set<AiStudioSettings>();
    public DbSet<MockupTemplate> MockupTemplates => Set<MockupTemplate>();
    public DbSet<MockupAsset> MockupAssets => Set<MockupAsset>();
    public DbSet<AiStudioBatch> AiStudioBatches => Set<AiStudioBatch>();
    public DbSet<AiStudioBatchItem> AiStudioBatchItems => Set<AiStudioBatchItem>();
    public DbSet<ZikScan> ZikScans => Set<ZikScan>();
    public DbSet<TrendingItem> TrendingItems => Set<TrendingItem>();
    public DbSet<ResearchKeyword> ResearchKeywords => Set<ResearchKeyword>();
    public DbSet<ResearchSeller> ResearchSellers => Set<ResearchSeller>();
    public DbSet<ResearchRun> ResearchRuns => Set<ResearchRun>();
    public DbSet<AgentTask> AgentTasks => Set<AgentTask>();
    public DbSet<ResearchDailyStat> ResearchDailyStats => Set<ResearchDailyStat>();
    public DbSet<RolePageAccess> RolePageAccess => Set<RolePageAccess>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AiStudioBatch>(entity =>
        {
            entity.HasMany(b => b.Items).WithOne().HasForeignKey(i => i.BatchId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(b => new { b.CreatedByUserId, b.CreatedAt });
            entity.Property(b => b.Status).HasMaxLength(20);
        });
        modelBuilder.Entity<AiStudioBatchItem>(entity =>
        {
            entity.HasIndex(i => new { i.BatchId, i.Position });
            entity.Property(i => i.Status).HasMaxLength(20);
            entity.Property(i => i.Error).HasMaxLength(500);
        });

        modelBuilder.Entity<RolePageAccess>(entity =>
        {
            entity.HasKey(x => new { x.Role, x.Path });
            entity.Property(x => x.Role).HasConversion<string>().HasMaxLength(32);
            entity.Property(x => x.Path).HasMaxLength(200);
        });

        modelBuilder.Entity<Team>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            entity.HasIndex(x => x.Name);
        });

        modelBuilder.Entity<TeamPricingSetting>(entity =>
        {
            entity.HasKey(x => x.TeamId);
            entity.Property(x => x.DefaultMarkupPercent).HasColumnType("numeric").HasDefaultValue(0m);
            entity.Property(x => x.RoundTo).HasPrecision(3, 2);
            entity.Property(x => x.SourceMarkupsJson).HasColumnType("jsonb").HasDefaultValue("{}").IsRequired();
            entity.HasOne(x => x.Team).WithOne().HasForeignKey<TeamPricingSetting>(x => x.TeamId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<User>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Email).HasMaxLength(320).IsRequired();
            entity.Property(x => x.PasswordHash).HasMaxLength(500).IsRequired();
            entity.Property(x => x.DisplayName).HasMaxLength(200).IsRequired();
            entity.Property(x => x.SecurityStamp).HasMaxLength(64).IsRequired();
            entity.Property(x => x.Role).HasConversion<string>().HasMaxLength(32);
            entity.HasIndex(x => x.Email).IsUnique();
            entity.HasIndex(x => x.TeamId);
            entity.HasOne(x => x.Team)
                .WithMany(x => x.Users)
                .HasForeignKey(x => x.TeamId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AuditLog>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Action).HasMaxLength(100).IsRequired();
            entity.Property(x => x.EntityType).HasMaxLength(100).IsRequired();
            entity.Property(x => x.EntityId).HasMaxLength(64);
            entity.HasIndex(x => x.CreatedAt);
        });

        modelBuilder.Entity<EbayAccount>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Environment).HasMaxLength(16).IsRequired();
            entity.Property(x => x.EbayUserId).HasMaxLength(64).IsRequired();
            entity.Property(x => x.Username).HasMaxLength(200);
            entity.Property(x => x.StoreName).HasMaxLength(200);
            entity.Property(x => x.DisplayName).HasMaxLength(120);
            entity.Property(x => x.ListingStyleHint).HasMaxLength(300);
            entity.Property(x => x.EncryptedAccessToken).HasColumnType("text");
            entity.Property(x => x.EncryptedRefreshToken).HasColumnType("text");
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            entity.Property(x => x.LastError).HasMaxLength(500);
            entity.Property(x => x.TotalFunds).HasPrecision(18, 2);
            entity.Property(x => x.AvailableFunds).HasPrecision(18, 2);
            entity.Property(x => x.ProcessingFunds).HasPrecision(18, 2);
            entity.Property(x => x.OnHoldFunds).HasPrecision(18, 2);
            entity.Property(x => x.FundsCurrency).HasMaxLength(3);
            entity.HasIndex(x => new { x.TeamId, x.EbayUserId, x.Environment });
            entity.HasOne(x => x.Team)
                .WithMany()
                .HasForeignKey(x => x.TeamId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<EbayAccountAssignment>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.EbayAccountId, x.UserId }).IsUnique();
            entity.HasOne(x => x.EbayAccount)
                .WithMany(x => x.Assignments)
                .HasForeignKey(x => x.EbayAccountId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.User)
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<UserApiKey>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).HasMaxLength(100).IsRequired();
            entity.Property(x => x.KeyPrefix).HasMaxLength(24).IsRequired();
            entity.Property(x => x.KeyHash).HasMaxLength(128).IsRequired();
            entity.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
            entity.HasIndex(x => x.KeyPrefix);
            entity.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Team).WithMany().HasForeignKey(x => x.TeamId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<SourceProduct>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Source).HasMaxLength(40).IsRequired();
            entity.Property(x => x.SourceProductId).HasMaxLength(120).IsRequired();
            entity.Property(x => x.SourceUrl).HasMaxLength(2000).IsRequired();
            entity.Property(x => x.Title).HasMaxLength(500).IsRequired();
            entity.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            entity.Property(x => x.Price).HasPrecision(18, 2);
            entity.Property(x => x.ImagesJson).HasColumnType("text");
            entity.Property(x => x.VariantsJson).HasColumnType("text");
            entity.Property(x => x.ItemSpecificsJson).HasColumnType("text");
            entity.Property(x => x.RawJson).HasColumnType("text");
            entity.Property(x => x.Fingerprint).HasMaxLength(64);
            entity.Property(x => x.Channel).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.PodKind).HasConversion<string>().HasMaxLength(16);
            entity.HasIndex(x => new { x.TeamId, x.Source, x.SourceProductId, x.Channel });
            entity.HasIndex(x => new { x.TeamId, x.Fingerprint });
            entity.HasIndex(x => new { x.TeamId, x.Channel });
            entity.HasOne(x => x.Team).WithMany().HasForeignKey(x => x.TeamId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<EbayCsvWorkspace>(entity =>
        {
            entity.HasKey(x => new { x.TeamId, x.OwnerUserId });
            entity.Property(x => x.ConfigJson).HasColumnType("text").IsRequired();
            entity.Property(x => x.CatalogJson).HasColumnType("text");
            entity.Property(x => x.SiteErrorsJson).HasColumnType("text").IsRequired();
            entity.HasOne(x => x.Team).WithMany().HasForeignKey(x => x.TeamId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<EbayCsvProduct>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.ExternalId).HasMaxLength(20).IsRequired();
            entity.Property(x => x.DataJson).HasColumnType("text").IsRequired();
            entity.Property(x => x.UpdatedByName).HasMaxLength(200);
            entity.HasIndex(x => new { x.TeamId, x.OwnerUserId, x.ExternalId }).IsUnique();
            entity.HasOne(x => x.Team).WithMany().HasForeignKey(x => x.TeamId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ListingTemplate>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).HasMaxLength(120).IsRequired();
            entity.Property(x => x.TitlePattern).HasMaxLength(200).IsRequired();
            entity.Property(x => x.DescriptionPattern).HasColumnType("text").IsRequired();
            entity.Property(x => x.MarketplaceId).HasMaxLength(20).IsRequired();
            entity.Property(x => x.DefaultCategoryId).HasMaxLength(40);
            entity.Property(x => x.AspectsJson).HasColumnType("text");
            entity.Property(x => x.Channel).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.PodKind).HasConversion<string>().HasMaxLength(16);
            entity.HasIndex(x => new { x.TeamId, x.Channel, x.PodKind });
            entity.HasOne(x => x.Team).WithMany().HasForeignKey(x => x.TeamId).OnDelete(DeleteBehavior.Restrict);
        });

        // Taxonomy là metadata công khai theo sàn, nên các team dùng chung một bản cache.
        modelBuilder.Entity<EbayCategoryAspectCache>(entity =>
        {
            entity.HasKey(x => new { x.MarketplaceId, x.CategoryId });
            entity.Property(x => x.MarketplaceId).HasMaxLength(20);
            entity.Property(x => x.CategoryId).HasMaxLength(40);
            entity.Property(x => x.PayloadJson).HasColumnType("text").IsRequired();
        });

        modelBuilder.Entity<ProductBulkJob>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Kind).HasMaxLength(32).IsRequired();
            entity.Property(x => x.Status).HasMaxLength(16).IsRequired();
            entity.Property(x => x.ProductIdsJson).HasColumnType("text").IsRequired();
            entity.Property(x => x.OptionsJson).HasColumnType("text").IsRequired();
            entity.Property(x => x.ResultJson).HasColumnType("text").IsRequired();
            entity.Property(x => x.Error).HasMaxLength(500);
            entity.HasIndex(x => new { x.TeamId, x.CreatedAt });
            entity.HasOne<Team>().WithMany().HasForeignKey(x => x.TeamId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<User>().WithMany().HasForeignKey(x => x.RequestedByUserId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Product>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.CategoryId).HasMaxLength(40);
            // Mặc định giúp dữ liệu/client cũ tiếp tục hoạt động sau migration.
            entity.Property(x => x.MarketplaceId).HasMaxLength(20).HasDefaultValue("EBAY_US").IsRequired();
            entity.Property(x => x.Sku).HasMaxLength(80).IsRequired();
            entity.Property(x => x.Title).HasMaxLength(500).IsRequired();
            entity.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            entity.Property(x => x.SalePrice).HasPrecision(18, 2);
            entity.Property(x => x.CostPrice).HasPrecision(18, 2);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.Channel).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.PodKind).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.ImageProcessingStatus).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.AiProcessingStatus).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.AiSuggestedAspectsJson).HasColumnType("text");
            entity.Property(x => x.AiWarningsJson).HasColumnType("text");
            // Dữ liệu cũ có tag rỗng; xóa user không được xóa sản phẩm trong kho.
            entity.Property(x => x.TagsJson).HasColumnType("jsonb").HasDefaultValue("[]").IsRequired();
            entity.HasOne(x => x.AssigneeUser).WithMany().HasForeignKey(x => x.AssigneeUserId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(x => new { x.TeamId, x.Sku }).IsUnique();
            entity.HasIndex(x => new { x.TeamId, x.Channel });
            entity.HasOne(x => x.Team).WithMany().HasForeignKey(x => x.TeamId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.SourceProduct)
                .WithMany()
                .HasForeignKey(x => x.SourceProductId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(x => x.ListingTemplate)
                .WithMany()
                .HasForeignKey(x => x.ListingTemplateId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<ProductImage>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Url).HasMaxLength(2000).IsRequired();
            entity.Property(x => x.OriginalUrl).HasMaxLength(2000);
            entity.Property(x => x.Processing).HasMaxLength(32);
            entity.HasOne(x => x.Product).WithMany(x => x.Images).HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ProductAspect>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).HasMaxLength(100).IsRequired();
            entity.Property(x => x.Value).HasMaxLength(400).IsRequired();
            entity.Property(x => x.Source).HasMaxLength(16).HasDefaultValue("user").IsRequired();
            entity.Property(x => x.SortOrder).HasDefaultValue(0);
            entity.HasOne(x => x.Product).WithMany(x => x.Aspects).HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ProductVariant>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Size).HasMaxLength(40).IsRequired();
            entity.Property(x => x.Color).HasMaxLength(40).IsRequired();
            entity.Property(x => x.Sku).HasMaxLength(80).IsRequired();
            entity.Property(x => x.SalePrice).HasPrecision(18, 2);
            entity.Property(x => x.ListPrice).HasPrecision(18, 2);
            entity.Property(x => x.CostPrice).HasPrecision(18, 2);
            entity.Property(x => x.ImageUrl).HasMaxLength(2000);
            entity.HasIndex(x => new { x.ProductId, x.Sku }).IsUnique();
            entity.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Listing>(entity =>
        {
            entity.Property(x => x.Title).HasMaxLength(80);
            entity.Property(x => x.Description).HasColumnType("text");
            entity.Property(x => x.ImageOrderJson).HasColumnType("text");
            entity.Property(x => x.VariantSeed).HasDefaultValue(0);
            entity.Property(x => x.VariantSource).HasMaxLength(16);
            entity.HasKey(x => x.Id);
            entity.Property(x => x.MarketplaceId).HasMaxLength(20).IsRequired();
            entity.Property(x => x.CategoryId).HasMaxLength(40).IsRequired();
            entity.Property(x => x.Sku).HasMaxLength(80).IsRequired();
            entity.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            entity.Property(x => x.ItemLocation).HasMaxLength(200).IsRequired();
            entity.Property(x => x.MerchantLocationKey).HasMaxLength(80).IsRequired();
            entity.Property(x => x.FulfillmentPolicyId).HasMaxLength(80).IsRequired();
            entity.Property(x => x.PaymentPolicyId).HasMaxLength(80).IsRequired();
            entity.Property(x => x.ReturnPolicyId).HasMaxLength(80).IsRequired();
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            entity.Property(x => x.Channel).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.EbayOfferId).HasMaxLength(80);
            entity.Property(x => x.EbayListingId).HasMaxLength(80);
            entity.Property(x => x.LastError).HasMaxLength(500);
            entity.Property(x => x.LastErrorCode).HasMaxLength(40);
            entity.Property(x => x.CorrelationId).HasMaxLength(64).IsRequired();
            entity.Property(x => x.Price).HasPrecision(18, 2);
            entity.HasIndex(x => new { x.EbayAccountId, x.Sku });
            entity.HasIndex(x => new { x.TeamId, x.Channel });
            entity.HasOne(x => x.Team).WithMany().HasForeignKey(x => x.TeamId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.EbayAccount).WithMany().HasForeignKey(x => x.EbayAccountId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ListingOperationLog>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Operation).HasMaxLength(40).IsRequired();
            entity.Property(x => x.CorrelationId).HasMaxLength(64).IsRequired();
            entity.Property(x => x.EbayErrorCode).HasMaxLength(40);
            entity.Property(x => x.EbayErrorDomain).HasMaxLength(80);
            entity.Property(x => x.Field).HasMaxLength(80);
            entity.Property(x => x.Message).HasMaxLength(500);
            entity.HasIndex(x => x.ListingId);
            entity.HasOne(x => x.Listing).WithMany(x => x.Logs).HasForeignKey(x => x.ListingId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<EbayOrder>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.EbayOrderId).HasMaxLength(80).IsRequired();
            entity.Property(x => x.BuyerUsername).HasMaxLength(200);
            entity.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            entity.Property(x => x.PaymentStatus).HasMaxLength(40);
            entity.Property(x => x.FulfillmentStatus).HasMaxLength(40);
            entity.Property(x => x.ShippingSummary).HasMaxLength(400);
            entity.Property(x => x.Total).HasPrecision(18, 2);
            entity.Property(x => x.PipelineStatus).HasConversion<string>().HasMaxLength(24);
            entity.Property(x => x.PaymentHoldReason).HasMaxLength(200);
            entity.Property(x => x.PaymentHoldAmount).HasPrecision(18, 2);
            entity.Property(x => x.PaymentHoldState).HasMaxLength(40);
            entity.Property(x => x.SalesRecordReference).HasMaxLength(80);
            entity.Property(x => x.ShipToPostalCode).HasMaxLength(20);
            entity.Property(x => x.ShipToCity).HasMaxLength(100);
            entity.Property(x => x.ShipToState).HasMaxLength(50);
            entity.Property(x => x.CancelState).HasMaxLength(30);
            entity.HasIndex(x => new { x.EbayAccountId, x.EbayOrderId }).IsUnique();
            entity.HasIndex(x => new { x.TeamId, x.PipelineStatus });
            entity.HasIndex(x => x.AssigneeUserId);
            entity.HasOne(x => x.EbayAccount).WithMany().HasForeignKey(x => x.EbayAccountId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Assignee).WithMany().HasForeignKey(x => x.AssigneeUserId).OnDelete(DeleteBehavior.SetNull);
            // L16: người kéo đơn — khai báo tường minh để EF không tạo khóa ngoại bóng PulledById.
            entity.HasOne(x => x.PulledBy).WithMany().HasForeignKey(x => x.PulledByUserId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<OrderFinance>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.ItemSubtotal).HasPrecision(18, 2);
            entity.Property(x => x.ShippingPaidByBuyer).HasPrecision(18, 2);
            entity.Property(x => x.TaxCollected).HasPrecision(18, 2);
            entity.Property(x => x.Discount).HasPrecision(18, 2);
            entity.Property(x => x.TotalReceived).HasPrecision(18, 2);
            entity.Property(x => x.MarketplaceFee).HasPrecision(18, 2);
            entity.Property(x => x.ShippingCostMarketplace).HasPrecision(18, 2);
            entity.Property(x => x.ProductionCost).HasPrecision(18, 2);
            entity.Property(x => x.MarketplaceFeeSource).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.ShippingCostSource).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.ProductionCostSource).HasConversion<string>().HasMaxLength(24);
            entity.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            entity.HasIndex(x => x.OrderId).IsUnique();
            entity.HasOne(x => x.Order).WithOne(x => x.Finance).HasForeignKey<OrderFinance>(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Payout>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.ExternalPayoutId).HasMaxLength(80).IsRequired();
            entity.Property(x => x.Amount).HasPrecision(18, 2);
            entity.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            entity.Property(x => x.Status).HasMaxLength(40).IsRequired();
            entity.HasIndex(x => new { x.EbayAccountId, x.ExternalPayoutId }).IsUnique();
            entity.HasIndex(x => new { x.TeamId, x.PayoutDate });
            entity.HasOne(x => x.EbayAccount).WithMany().HasForeignKey(x => x.EbayAccountId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SettlementTransaction>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.ExternalTransactionId).HasMaxLength(80).IsRequired();
            entity.Property(x => x.ExternalPayoutId).HasMaxLength(80);
            entity.Property(x => x.ExternalOrderId).HasMaxLength(80);
            entity.Property(x => x.TransactionType).HasMaxLength(40).IsRequired();
            entity.Property(x => x.Amount).HasPrecision(18, 2);
            entity.Property(x => x.FeeAmount).HasPrecision(18, 2);
            entity.Property(x => x.AdFeeAmount).HasPrecision(18, 2);
            entity.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            entity.Property(x => x.Memo).HasMaxLength(400);
            entity.Property(x => x.MatchStatus).HasConversion<string>().HasMaxLength(16);
            entity.HasIndex(x => new { x.EbayAccountId, x.ExternalTransactionId }).IsUnique();
            entity.HasIndex(x => new { x.TeamId, x.MatchStatus });
            entity.HasIndex(x => x.OrderId);
            entity.HasOne(x => x.EbayAccount).WithMany().HasForeignKey(x => x.EbayAccountId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Order).WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<CogsEntry>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.CostPrice).HasPrecision(18, 2);
            entity.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            entity.Property(x => x.Note).HasMaxLength(300);
            entity.HasIndex(x => new { x.ProductId, x.EffectiveFrom });
            entity.HasIndex(x => x.TeamId);
            entity.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<WorkTask>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Title).HasMaxLength(300).IsRequired();
            entity.Property(x => x.Description).HasColumnType("text");
            entity.Property(x => x.Type).HasConversion<string>().HasMaxLength(24);
            entity.Property(x => x.Department).HasConversion<string>().HasMaxLength(24);
            entity.Property(x => x.Priority).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.LinkedEntityType).HasMaxLength(40);
            entity.Property(x => x.LinkedEntityReference).HasMaxLength(240);
            entity.Property(x => x.ResultNote).HasColumnType("text");
            entity.HasIndex(x => new { x.TeamId, x.Status });
            entity.HasIndex(x => new { x.TeamId, x.Department, x.Status });
            entity.HasIndex(x => new { x.AssigneeUserId, x.Status });
            entity.HasIndex(x => new { x.CreatedByUserId, x.Status });
            entity.HasOne(x => x.Team).WithMany().HasForeignKey(x => x.TeamId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.CreatedBy).WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(x => x.Assignee).WithMany().HasForeignKey(x => x.AssigneeUserId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<AlertRule>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.EventKey).HasMaxLength(60).IsRequired();
            entity.Property(x => x.Channel).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.Template).HasColumnType("text");
            entity.HasIndex(x => new { x.TeamId, x.EventKey });
        });

        modelBuilder.Entity<AlertDelivery>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.EventKey).HasMaxLength(60).IsRequired();
            entity.Property(x => x.Channel).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.DedupeKey).HasMaxLength(240).IsRequired();
            entity.Property(x => x.Title).HasMaxLength(300).IsRequired();
            entity.Property(x => x.Message).HasColumnType("text").IsRequired();
            entity.Property(x => x.TargetUrl).HasMaxLength(500);
            entity.Property(x => x.LinkedEntityType).HasMaxLength(40);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(24);
            entity.Property(x => x.FailureReason).HasMaxLength(500);
            entity.HasIndex(x => new { x.AlertRuleId, x.DedupeKey }).IsUnique();
            entity.HasIndex(x => new { x.TeamId, x.DetectedAt });
        });

        modelBuilder.Entity<AlertReadReceipt>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.AlertDeliveryId, x.UserId }).IsUnique();
            entity.HasIndex(x => new { x.UserId, x.ReadAt });
            entity.HasOne(x => x.AlertDelivery)
                .WithMany(x => x.ReadReceipts)
                .HasForeignKey(x => x.AlertDeliveryId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.User)
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<EbayOrderLine>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.LineItemId).HasMaxLength(80).IsRequired();
            entity.Property(x => x.Sku).HasMaxLength(80);
            entity.Property(x => x.Title).HasMaxLength(500);
            entity.Property(x => x.Price).HasPrecision(18, 2);
            entity.Property(x => x.VariationSummary).HasMaxLength(500);
            entity.Property(x => x.ItemId).HasMaxLength(40);
            entity.Property(x => x.ImageUrl).HasMaxLength(1000);
            entity.Property(x => x.TrackingNumber).HasMaxLength(100);
            entity.Property(x => x.ShippingCarrier).HasMaxLength(60);
            entity.HasIndex(x => new { x.OrderId, x.LineItemId }).IsUnique();
            entity.HasOne(x => x.Order).WithMany(x => x.Lines).HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SyncCheckpoint>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.JobName).HasMaxLength(40).IsRequired();
            entity.Property(x => x.CursorToken).HasMaxLength(200);
            entity.Property(x => x.LastError).HasMaxLength(500);
            entity.HasIndex(x => new { x.EbayAccountId, x.JobName }).IsUnique();
            entity.HasIndex(x => new { x.ConsecutiveFailures, x.LastFailedAt });
        });

        modelBuilder.Entity<Conversation>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.ExternalConversationId).HasMaxLength(120);
            entity.Property(x => x.BuyerUsername).HasMaxLength(200).IsRequired();
            entity.Property(x => x.ItemId).HasMaxLength(80);
            entity.Property(x => x.ItemTitle).HasMaxLength(300);
            entity.Property(x => x.ItemImageUrl).HasMaxLength(1000);
            // Không duy nhất: eBay tách hội thoại theo conversationId, cùng người mua + item có thể có nhiều thread
            // (thư hệ thống "Item sold" / "Buyer paid" cùng item, hoặc khách mở thread mới). Duy nhất chỉ theo ExternalConversationId.
            entity.HasIndex(x => new { x.EbayAccountId, x.BuyerUsername, x.ItemId });
            entity.HasIndex(x => new { x.EbayAccountId, x.ExternalConversationId })
                .IsUnique()
                .HasFilter("\"ExternalConversationId\" IS NOT NULL");
            entity.Property(x => x.State).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
            entity.HasIndex(x => new { x.TeamId, x.State });
            entity.HasIndex(x => x.AssigneeUserId);
            entity.HasOne(x => x.EbayAccount).WithMany().HasForeignKey(x => x.EbayAccountId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Assignee).WithMany().HasForeignKey(x => x.AssigneeUserId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Macro>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).HasMaxLength(120).IsRequired();
            entity.Property(x => x.Body).HasColumnType("text").IsRequired();
            entity.HasIndex(x => new { x.TeamId, x.Name });
        });

        modelBuilder.Entity<InboxMessage>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.ExternalMessageId).HasMaxLength(120).IsRequired();
            entity.Property(x => x.Direction).HasMaxLength(16).IsRequired();
            entity.Property(x => x.Body).HasColumnType("text");
            entity.HasIndex(x => new { x.ConversationId, x.ExternalMessageId }).IsUnique();
            entity.HasOne(x => x.Conversation).WithMany(x => x.Messages).HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<WebhookEvent>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.EventId).HasMaxLength(120).IsRequired();
            entity.Property(x => x.Topic).HasMaxLength(80).IsRequired();
            entity.HasIndex(x => x.EventId).IsUnique();
        });

        modelBuilder.Entity<ZikConnection>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.EncryptedAccessToken).HasColumnType("text");
            entity.Property(x => x.EncryptedCookies).HasColumnType("text");
            entity.Property(x => x.LastLoginError).HasMaxLength(500);
            entity.Property(x => x.LastSyncError).HasMaxLength(500);
            entity.Property(x => x.LastSyncErrorCode).HasMaxLength(40);
            entity.Property(x => x.LastSyncStatsJson).HasColumnType("text");
            entity.Property(x => x.AutoScanFiltersJson).HasColumnType("text");
            entity.Property(x => x.ResearchLastError).HasMaxLength(500);
            entity.Property(x => x.ResearchMinPrice).HasPrecision(18, 2);
            entity.Property(x => x.ResearchMaxPrice).HasPrecision(18, 2);
        });

        modelBuilder.Entity<ZikScan>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Tool).HasMaxLength(20).IsRequired();
            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Supplier).HasMaxLength(10).IsRequired();
            entity.Property(x => x.FiltersJson).HasColumnType("text");
            entity.HasIndex(x => x.ZikScanId).IsUnique();
        });

        modelBuilder.Entity<TrendingItem>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Supplier).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.Origin).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.SupplierItemId).HasMaxLength(40);
            entity.Property(x => x.SupplierUrl).HasMaxLength(2000);
            entity.Property(x => x.SupplierTitle).HasMaxLength(500);
            entity.Property(x => x.SupplierImageUrl).HasMaxLength(2000);
            entity.Property(x => x.SupplierPrice).HasPrecision(18, 2);
            entity.Property(x => x.SupplierPreviousPrice).HasPrecision(18, 2);
            entity.Property(x => x.EbayItemId).HasMaxLength(40).IsRequired();
            entity.Property(x => x.EbayUrl).HasMaxLength(2000).IsRequired();
            entity.Property(x => x.EbayTitle).HasMaxLength(500);
            entity.Property(x => x.EbayImageUrl).HasMaxLength(2000);
            entity.Property(x => x.EbaySeller).HasMaxLength(120);
            entity.Property(x => x.EbayPrice).HasPrecision(18, 2);
            entity.Property(x => x.Profit).HasPrecision(18, 2);
            entity.Property(x => x.RoiPercent).HasPrecision(9, 2);
            entity.Property(x => x.SellThroughPercent).HasPrecision(9, 2);
            entity.Property(x => x.SuccessRatePercent).HasPrecision(9, 2);
            entity.Property(x => x.Upc).HasMaxLength(40);
            entity.Property(x => x.OriginKeyword).HasMaxLength(120);
            entity.Property(x => x.ProposedByAgent).HasMaxLength(100);
            entity.Property(x => x.ProposalReason).HasMaxLength(1000);
            entity.Property(x => x.EvidenceJson).HasColumnType("text");
            entity.Property(x => x.SupplierFoundBy).HasMaxLength(100);
            entity.Property(x => x.SupplierRating).HasPrecision(4, 2);
            entity.HasIndex(x => new { x.Supplier, x.EbayItemId }).IsUnique();
            entity.HasIndex(x => new { x.Status, x.LastSeenAt });
            entity.HasIndex(x => new { x.Status, x.Score });
            entity.HasIndex(x => new { x.Origin, x.LastSeenAt });
            entity.HasIndex(x => x.ResearchKeywordId);
            entity.HasIndex(x => x.SupplierItemId);
            entity.HasIndex(x => x.FirstSeenAt);
            entity.HasIndex(x => new { x.ProposedByApiKeyId, x.FirstSeenAt });
        });

        modelBuilder.Entity<ResearchKeyword>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Keyword).HasMaxLength(120).IsRequired();
            entity.Property(x => x.Source).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.Heat).HasConversion<string>().HasMaxLength(8);
            entity.Property(x => x.SourceDetail).HasMaxLength(200);
            entity.Property(x => x.Reason).HasMaxLength(1000);
            entity.Property(x => x.LastError).HasMaxLength(500);
            entity.Property(x => x.CreatedByAgent).HasMaxLength(100);
            entity.Property(x => x.ZikAveragePrice).HasPrecision(18, 2);
            entity.Property(x => x.TerapeakSellThroughPercent).HasPrecision(9, 2);
            entity.Property(x => x.TerapeakAveragePrice).HasPrecision(18, 2);
            entity.Property(x => x.TerapeakPriceChangePercent).HasPrecision(9, 2);
            entity.Property(x => x.TerapeakAverageShipping).HasPrecision(18, 2);
            entity.Property(x => x.TerapeakFreeShippingPercent).HasPrecision(9, 2);
            entity.Property(x => x.TerapeakRevenue).HasPrecision(18, 2);
            entity.HasIndex(x => x.Keyword).IsUnique();
            entity.HasIndex(x => new { x.Status, x.NextRunAt });
            entity.HasIndex(x => new { x.Heat, x.Score });
            entity.HasIndex(x => new { x.Source, x.CreatedAt });
            entity.HasIndex(x => new { x.CreatedByApiKeyId, x.CreatedAt });
        });

        modelBuilder.Entity<ResearchSeller>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.SellerName).HasMaxLength(120).IsRequired();
            entity.Property(x => x.Source).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.Heat).HasConversion<string>().HasMaxLength(8);
            entity.Property(x => x.SourceDetail).HasMaxLength(200);
            entity.Property(x => x.Reason).HasMaxLength(1000);
            entity.Property(x => x.LastError).HasMaxLength(500);
            entity.Property(x => x.CreatedByAgent).HasMaxLength(100);
            entity.Property(x => x.CountryCode).HasMaxLength(8);
            entity.Property(x => x.SellThroughPercent).HasPrecision(9, 2);
            entity.Property(x => x.TotalEarnings).HasPrecision(18, 2);
            entity.Property(x => x.AveragePrice).HasPrecision(18, 2);
            entity.HasIndex(x => x.SellerName).IsUnique();
            entity.HasIndex(x => new { x.Status, x.NextRunAt });
            entity.HasIndex(x => new { x.Source, x.CreatedAt });
        });

        modelBuilder.Entity<ResearchRun>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Source).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.AveragePrice).HasPrecision(18, 2);
            entity.Property(x => x.SellThroughPercent).HasPrecision(9, 2);
            entity.Property(x => x.Revenue).HasPrecision(18, 2);
            entity.Property(x => x.ReportedBy).HasMaxLength(100);
            entity.HasIndex(x => new { x.KeywordId, x.RanAt });
            entity.HasIndex(x => new { x.SellerId, x.RanAt });
            entity.HasIndex(x => new { x.Day, x.Source });
        });

        modelBuilder.Entity<ResearchDailyStat>(entity =>
        {
            entity.HasKey(x => x.Day);
        });

        modelBuilder.Entity<AgentTask>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Type).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.PayloadJson).HasColumnType("text");
            entity.Property(x => x.LeasedBy).HasMaxLength(100);
            entity.Property(x => x.CompletedBy).HasMaxLength(100);
            entity.Property(x => x.Error).HasMaxLength(500);
            entity.Property(x => x.Version).IsConcurrencyToken();
            entity.HasIndex(x => new { x.Status, x.Type, x.Priority });
            entity.HasIndex(x => new { x.LeasedByApiKeyId, x.Status });
            entity.HasIndex(x => x.KeywordId);
            entity.HasIndex(x => x.TrendingItemId);
        });

        ConfigureAccountVisibility(modelBuilder);
        base.OnModelCreating(modelBuilder);
    }
}

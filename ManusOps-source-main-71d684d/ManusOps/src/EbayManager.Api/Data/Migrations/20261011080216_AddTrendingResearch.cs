using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EbayManager.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTrendingResearch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Mặc định cho dòng đã có: khóa API cũ là khóa extension; nhịp nghiên cứu 20 giây, trần 3.000/ngày, lưu listing bán ≥10 giá $10–150.
            migrationBuilder.AddColumn<bool>(
                name: "AgentKeywordsNeedReview",
                table: "ZikConnections",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CatalogHarvestedAt",
                table: "ZikConnections",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ResearchCallsDate",
                table: "ZikConnections",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ResearchCallsToday",
                table: "ZikConnections",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "ResearchDailyCap",
                table: "ZikConnections",
                type: "integer",
                nullable: false,
                defaultValue: 3000);

            migrationBuilder.AddColumn<bool>(
                name: "ResearchEnabled",
                table: "ZikConnections",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "ResearchIntervalSeconds",
                table: "ZikConnections",
                type: "integer",
                nullable: false,
                defaultValue: 20);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ResearchLastCallAt",
                table: "ZikConnections",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ResearchLastError",
                table: "ZikConnections",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ResearchMaxPrice",
                table: "ZikConnections",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 150m);

            migrationBuilder.AddColumn<int>(
                name: "ResearchMinItemSales",
                table: "ZikConnections",
                type: "integer",
                nullable: false,
                defaultValue: 10);

            migrationBuilder.AddColumn<decimal>(
                name: "ResearchMinPrice",
                table: "ZikConnections",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 10m);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ResearchPausedUntil",
                table: "ZikConnections",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ResearchSourcesRefreshedAt",
                table: "ZikConnections",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "CanReviewAgentProposals",
                table: "Users",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Kind",
                table: "UserApiKeys",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Extension");

            migrationBuilder.AddColumn<string>(
                name: "EvidenceJson",
                table: "TrendingItems",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OriginKeyword",
                table: "TrendingItems",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PreviousSales",
                table: "TrendingItems",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProposalReason",
                table: "TrendingItems",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProposedByAgent",
                table: "TrendingItems",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ProposedByApiKeyId",
                table: "TrendingItems",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ResearchKeywordId",
                table: "TrendingItems",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ReviewedAt",
                table: "TrendingItems",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReviewedByUserId",
                table: "TrendingItems",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Sales7d",
                table: "TrendingItems",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SalesUpdatedAt",
                table: "TrendingItems",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Score",
                table: "TrendingItems",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SupplierFoundBy",
                table: "TrendingItems",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "SupplierRating",
                table: "TrendingItems",
                type: "numeric(4,2)",
                precision: 4,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SupplierReviews",
                table: "TrendingItems",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Upc",
                table: "TrendingItems",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "AgentTasks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Priority = table.Column<int>(type: "integer", nullable: false),
                    KeywordId = table.Column<Guid>(type: "uuid", nullable: true),
                    TrendingItemId = table.Column<Guid>(type: "uuid", nullable: true),
                    PayloadJson = table.Column<string>(type: "text", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RequestedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    LeasedByApiKeyId = table.Column<Guid>(type: "uuid", nullable: true),
                    LeasedBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    LeaseUntil = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CompletedBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AgentTasks", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ResearchDailyStats",
                columns: table => new
                {
                    Day = table.Column<DateOnly>(type: "date", nullable: false),
                    HotKeywords = table.Column<int>(type: "integer", nullable: false),
                    ActiveKeywords = table.Column<int>(type: "integer", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ResearchDailyStats", x => x.Day);
                });

            migrationBuilder.CreateTable(
                name: "ResearchKeywords",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Keyword = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    SourceDetail = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Priority = table.Column<int>(type: "integer", nullable: false),
                    NextRunAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastRunAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RunCount = table.Column<int>(type: "integer", nullable: false),
                    LastError = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ZikSales = table.Column<int>(type: "integer", nullable: true),
                    ZikPreviousSales = table.Column<int>(type: "integer", nullable: true),
                    ZikListingsWithSales = table.Column<int>(type: "integer", nullable: true),
                    ZikListingsReturned = table.Column<int>(type: "integer", nullable: true),
                    ZikTotalListings = table.Column<long>(type: "bigint", nullable: true),
                    ZikAveragePrice = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    ZikSellers = table.Column<int>(type: "integer", nullable: true),
                    ZikAmazonDropshipListings = table.Column<int>(type: "integer", nullable: true),
                    TerapeakAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    TerapeakSold = table.Column<int>(type: "integer", nullable: true),
                    TerapeakPreviousSold = table.Column<int>(type: "integer", nullable: true),
                    TerapeakSoldListings = table.Column<int>(type: "integer", nullable: true),
                    TerapeakUnsoldListings = table.Column<int>(type: "integer", nullable: true),
                    TerapeakSellThroughPercent = table.Column<decimal>(type: "numeric(9,2)", precision: 9, scale: 2, nullable: true),
                    TerapeakSellers = table.Column<int>(type: "integer", nullable: true),
                    TerapeakAveragePrice = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    TerapeakPriceChangePercent = table.Column<decimal>(type: "numeric(9,2)", precision: 9, scale: 2, nullable: true),
                    TerapeakAverageShipping = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    TerapeakFreeShippingPercent = table.Column<decimal>(type: "numeric(9,2)", precision: 9, scale: 2, nullable: true),
                    TerapeakRevenue = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    TerapeakActiveListings = table.Column<int>(type: "integer", nullable: true),
                    Score = table.Column<int>(type: "integer", nullable: true),
                    PreviousScore = table.Column<int>(type: "integer", nullable: true),
                    Heat = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    HotSince = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedByApiKeyId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedByAgent = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ReviewedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ResearchKeywords", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ResearchRuns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    KeywordId = table.Column<Guid>(type: "uuid", nullable: true),
                    SellerId = table.Column<Guid>(type: "uuid", nullable: true),
                    RanAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Day = table.Column<DateOnly>(type: "date", nullable: false),
                    Sales = table.Column<int>(type: "integer", nullable: true),
                    ListingsWithSales = table.Column<int>(type: "integer", nullable: true),
                    ListingsReturned = table.Column<int>(type: "integer", nullable: true),
                    TotalListings = table.Column<long>(type: "bigint", nullable: true),
                    Sellers = table.Column<int>(type: "integer", nullable: true),
                    AveragePrice = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    SellThroughPercent = table.Column<decimal>(type: "numeric(9,2)", precision: 9, scale: 2, nullable: true),
                    Revenue = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    AmazonDropshipListings = table.Column<int>(type: "integer", nullable: true),
                    Score = table.Column<int>(type: "integer", nullable: true),
                    ItemsSaved = table.Column<int>(type: "integer", nullable: false),
                    ItemsCreated = table.Column<int>(type: "integer", nullable: false),
                    ReportedBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ResearchRuns", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ResearchSellers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SellerName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    SourceDetail = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Priority = table.Column<int>(type: "integer", nullable: false),
                    NextRunAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastRunAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RunCount = table.Column<int>(type: "integer", nullable: false),
                    LastError = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ActiveListings = table.Column<int>(type: "integer", nullable: true),
                    SellThroughPercent = table.Column<decimal>(type: "numeric(9,2)", precision: 9, scale: 2, nullable: true),
                    QuantitySold = table.Column<int>(type: "integer", nullable: true),
                    PreviousQuantitySold = table.Column<int>(type: "integer", nullable: true),
                    TotalEarnings = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    AveragePrice = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    Feedback = table.Column<long>(type: "bigint", nullable: true),
                    CountryCode = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    IsAmazonDropship = table.Column<bool>(type: "boolean", nullable: false),
                    IsWalmartDropship = table.Column<bool>(type: "boolean", nullable: false),
                    IsAliDropship = table.Column<bool>(type: "boolean", nullable: false),
                    Score = table.Column<int>(type: "integer", nullable: true),
                    Heat = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedByApiKeyId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedByAgent = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ResearchSellers", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TrendingItems_FirstSeenAt",
                table: "TrendingItems",
                column: "FirstSeenAt");

            migrationBuilder.CreateIndex(
                name: "IX_TrendingItems_Origin_LastSeenAt",
                table: "TrendingItems",
                columns: new[] { "Origin", "LastSeenAt" });

            migrationBuilder.CreateIndex(
                name: "IX_TrendingItems_ProposedByApiKeyId_FirstSeenAt",
                table: "TrendingItems",
                columns: new[] { "ProposedByApiKeyId", "FirstSeenAt" });

            migrationBuilder.CreateIndex(
                name: "IX_TrendingItems_ResearchKeywordId",
                table: "TrendingItems",
                column: "ResearchKeywordId");

            migrationBuilder.CreateIndex(
                name: "IX_TrendingItems_Status_Score",
                table: "TrendingItems",
                columns: new[] { "Status", "Score" });

            migrationBuilder.CreateIndex(
                name: "IX_AgentTasks_KeywordId",
                table: "AgentTasks",
                column: "KeywordId");

            migrationBuilder.CreateIndex(
                name: "IX_AgentTasks_LeasedByApiKeyId_Status",
                table: "AgentTasks",
                columns: new[] { "LeasedByApiKeyId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_AgentTasks_Status_Type_Priority",
                table: "AgentTasks",
                columns: new[] { "Status", "Type", "Priority" });

            migrationBuilder.CreateIndex(
                name: "IX_AgentTasks_TrendingItemId",
                table: "AgentTasks",
                column: "TrendingItemId");

            migrationBuilder.CreateIndex(
                name: "IX_ResearchKeywords_CreatedByApiKeyId_CreatedAt",
                table: "ResearchKeywords",
                columns: new[] { "CreatedByApiKeyId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ResearchKeywords_Heat_Score",
                table: "ResearchKeywords",
                columns: new[] { "Heat", "Score" });

            migrationBuilder.CreateIndex(
                name: "IX_ResearchKeywords_Keyword",
                table: "ResearchKeywords",
                column: "Keyword",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ResearchKeywords_Source_CreatedAt",
                table: "ResearchKeywords",
                columns: new[] { "Source", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ResearchKeywords_Status_NextRunAt",
                table: "ResearchKeywords",
                columns: new[] { "Status", "NextRunAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ResearchRuns_Day_Source",
                table: "ResearchRuns",
                columns: new[] { "Day", "Source" });

            migrationBuilder.CreateIndex(
                name: "IX_ResearchRuns_KeywordId_RanAt",
                table: "ResearchRuns",
                columns: new[] { "KeywordId", "RanAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ResearchRuns_SellerId_RanAt",
                table: "ResearchRuns",
                columns: new[] { "SellerId", "RanAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ResearchSellers_SellerName",
                table: "ResearchSellers",
                column: "SellerName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ResearchSellers_Source_CreatedAt",
                table: "ResearchSellers",
                columns: new[] { "Source", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ResearchSellers_Status_NextRunAt",
                table: "ResearchSellers",
                columns: new[] { "Status", "NextRunAt" });
            // Đếm / lọc sản phẩm theo tên seller không phân biệt hoa thường (tab Seller, trang Nên bán ngay).
            migrationBuilder.Sql("CREATE INDEX IF NOT EXISTS \"IX_TrendingItems_EbaySeller_lower\" ON \"TrendingItems\" (lower(\"EbaySeller\"));");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS \"IX_TrendingItems_EbaySeller_lower\";");
            migrationBuilder.DropTable(
                name: "AgentTasks");

            migrationBuilder.DropTable(
                name: "ResearchDailyStats");

            migrationBuilder.DropTable(
                name: "ResearchKeywords");

            migrationBuilder.DropTable(
                name: "ResearchRuns");

            migrationBuilder.DropTable(
                name: "ResearchSellers");

            migrationBuilder.DropIndex(
                name: "IX_TrendingItems_FirstSeenAt",
                table: "TrendingItems");

            migrationBuilder.DropIndex(
                name: "IX_TrendingItems_Origin_LastSeenAt",
                table: "TrendingItems");

            migrationBuilder.DropIndex(
                name: "IX_TrendingItems_ProposedByApiKeyId_FirstSeenAt",
                table: "TrendingItems");

            migrationBuilder.DropIndex(
                name: "IX_TrendingItems_ResearchKeywordId",
                table: "TrendingItems");

            migrationBuilder.DropIndex(
                name: "IX_TrendingItems_Status_Score",
                table: "TrendingItems");

            migrationBuilder.DropColumn(
                name: "AgentKeywordsNeedReview",
                table: "ZikConnections");

            migrationBuilder.DropColumn(
                name: "CatalogHarvestedAt",
                table: "ZikConnections");

            migrationBuilder.DropColumn(
                name: "ResearchCallsDate",
                table: "ZikConnections");

            migrationBuilder.DropColumn(
                name: "ResearchCallsToday",
                table: "ZikConnections");

            migrationBuilder.DropColumn(
                name: "ResearchDailyCap",
                table: "ZikConnections");

            migrationBuilder.DropColumn(
                name: "ResearchEnabled",
                table: "ZikConnections");

            migrationBuilder.DropColumn(
                name: "ResearchIntervalSeconds",
                table: "ZikConnections");

            migrationBuilder.DropColumn(
                name: "ResearchLastCallAt",
                table: "ZikConnections");

            migrationBuilder.DropColumn(
                name: "ResearchLastError",
                table: "ZikConnections");

            migrationBuilder.DropColumn(
                name: "ResearchMaxPrice",
                table: "ZikConnections");

            migrationBuilder.DropColumn(
                name: "ResearchMinItemSales",
                table: "ZikConnections");

            migrationBuilder.DropColumn(
                name: "ResearchMinPrice",
                table: "ZikConnections");

            migrationBuilder.DropColumn(
                name: "ResearchPausedUntil",
                table: "ZikConnections");

            migrationBuilder.DropColumn(
                name: "ResearchSourcesRefreshedAt",
                table: "ZikConnections");

            migrationBuilder.DropColumn(
                name: "CanReviewAgentProposals",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "UserApiKeys");

            migrationBuilder.DropColumn(
                name: "EvidenceJson",
                table: "TrendingItems");

            migrationBuilder.DropColumn(
                name: "OriginKeyword",
                table: "TrendingItems");

            migrationBuilder.DropColumn(
                name: "PreviousSales",
                table: "TrendingItems");

            migrationBuilder.DropColumn(
                name: "ProposalReason",
                table: "TrendingItems");

            migrationBuilder.DropColumn(
                name: "ProposedByAgent",
                table: "TrendingItems");

            migrationBuilder.DropColumn(
                name: "ProposedByApiKeyId",
                table: "TrendingItems");

            migrationBuilder.DropColumn(
                name: "ResearchKeywordId",
                table: "TrendingItems");

            migrationBuilder.DropColumn(
                name: "ReviewedAt",
                table: "TrendingItems");

            migrationBuilder.DropColumn(
                name: "ReviewedByUserId",
                table: "TrendingItems");

            migrationBuilder.DropColumn(
                name: "Sales7d",
                table: "TrendingItems");

            migrationBuilder.DropColumn(
                name: "SalesUpdatedAt",
                table: "TrendingItems");

            migrationBuilder.DropColumn(
                name: "Score",
                table: "TrendingItems");

            migrationBuilder.DropColumn(
                name: "SupplierFoundBy",
                table: "TrendingItems");

            migrationBuilder.DropColumn(
                name: "SupplierRating",
                table: "TrendingItems");

            migrationBuilder.DropColumn(
                name: "SupplierReviews",
                table: "TrendingItems");

            migrationBuilder.DropColumn(
                name: "Upc",
                table: "TrendingItems");
        }
    }
}

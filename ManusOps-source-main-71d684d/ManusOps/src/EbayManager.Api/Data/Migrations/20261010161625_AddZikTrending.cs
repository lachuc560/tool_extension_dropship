using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EbayManager.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddZikTrending : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TrendingItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Supplier = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    SupplierItemId = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    SupplierUrl = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    SupplierTitle = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    SupplierPrice = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    SupplierImageUrl = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    EbayItemId = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    EbayUrl = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    EbayTitle = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    EbayPrice = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    EbayImageUrl = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    EbaySeller = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    Sales = table.Column<int>(type: "integer", nullable: true),
                    SalesWindowDays = table.Column<int>(type: "integer", nullable: true),
                    TotalSold = table.Column<int>(type: "integer", nullable: true),
                    Competition = table.Column<int>(type: "integer", nullable: true),
                    Profit = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    RoiPercent = table.Column<decimal>(type: "numeric(9,2)", precision: 9, scale: 2, nullable: true),
                    SellThroughPercent = table.Column<decimal>(type: "numeric(9,2)", precision: 9, scale: 2, nullable: true),
                    SuccessRatePercent = table.Column<decimal>(type: "numeric(9,2)", precision: 9, scale: 2, nullable: true),
                    IsFire = table.Column<bool>(type: "boolean", nullable: false),
                    Origin = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    OriginRef = table.Column<long>(type: "bigint", nullable: true),
                    FirstSeenAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastSeenAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    TimesSeen = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    StatusChangedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    StatusChangedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    SourceProductId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrendingItems", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ZikConnections",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EncryptedAccessToken = table.Column<string>(type: "text", nullable: true),
                    AccessTokenExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EncryptedCookies = table.Column<string>(type: "text", nullable: true),
                    LastLoginAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastLoginError = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    LoginBlocked = table.Column<bool>(type: "boolean", nullable: false),
                    ConnectedSince = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastSyncAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastSyncRequestedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastSyncError = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    LastSyncErrorCode = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    LastSyncStatsJson = table.Column<string>(type: "text", nullable: true),
                    AutopilotScansLeft = table.Column<int>(type: "integer", nullable: true),
                    AutopilotScanLimit = table.Column<int>(type: "integer", nullable: true),
                    LimitsCheckedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AutoScanEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    AutoScanEveryDays = table.Column<int>(type: "integer", nullable: false),
                    AutoScanReserve = table.Column<int>(type: "integer", nullable: false),
                    AutoScanFiltersJson = table.Column<string>(type: "text", nullable: true),
                    LastAutoScanAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ZikConnections", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ZikScans",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ZikScanId = table.Column<long>(type: "bigint", nullable: false),
                    Tool = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Supplier = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    ItemFound = table.Column<int>(type: "integer", nullable: false),
                    ItemsPulled = table.Column<int>(type: "integer", nullable: false),
                    ZikCreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PulledAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    StartedByApp = table.Column<bool>(type: "boolean", nullable: false),
                    FiltersJson = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ZikScans", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TrendingItems_Status_LastSeenAt",
                table: "TrendingItems",
                columns: new[] { "Status", "LastSeenAt" });

            migrationBuilder.CreateIndex(
                name: "IX_TrendingItems_SupplierItemId",
                table: "TrendingItems",
                column: "SupplierItemId");

            migrationBuilder.CreateIndex(
                name: "IX_TrendingItems_Supplier_EbayItemId",
                table: "TrendingItems",
                columns: new[] { "Supplier", "EbayItemId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ZikScans_ZikScanId",
                table: "ZikScans",
                column: "ZikScanId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TrendingItems");

            migrationBuilder.DropTable(
                name: "ZikConnections");

            migrationBuilder.DropTable(
                name: "ZikScans");
        }
    }
}

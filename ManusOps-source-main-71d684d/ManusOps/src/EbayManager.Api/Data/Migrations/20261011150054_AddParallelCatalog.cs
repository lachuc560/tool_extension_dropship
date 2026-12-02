using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EbayManager.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddParallelCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CatalogDailyCap",
                table: "ZikConnections",
                type: "integer",
                nullable: false,
                defaultValue: 30000);

            migrationBuilder.AddColumn<int>(
                name: "ZikRateMax",
                table: "ZikConnections",
                type: "integer",
                nullable: false,
                defaultValue: 40);

            migrationBuilder.AddColumn<int>(
                name: "ZikRatePerMinute",
                table: "ZikConnections",
                type: "integer",
                nullable: true);

            // Vòng Explorer đổi cách đánh số bước (danh mục × khoảng giá × nhà cung cấp) → bắt đầu vòng mới ngay, không đọc nhầm vị trí cũ.
            migrationBuilder.Sql("""
                UPDATE "ZikConnections"
                SET "ExplorerCategoryIndex" = 0, "ExplorerPage" = 1, "ExplorerPageFailures" = 0,
                    "ExplorerSweepStartedAt" = NULL, "ExplorerSweepFinishedAt" = NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CatalogDailyCap",
                table: "ZikConnections");

            migrationBuilder.DropColumn(
                name: "ZikRateMax",
                table: "ZikConnections");

            migrationBuilder.DropColumn(
                name: "ZikRatePerMinute",
                table: "ZikConnections");
        }
    }
}

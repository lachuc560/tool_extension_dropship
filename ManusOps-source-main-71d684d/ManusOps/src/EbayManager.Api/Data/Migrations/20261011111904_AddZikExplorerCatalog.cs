using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EbayManager.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddZikExplorerCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "CatalogCallsDate",
                table: "ZikConnections",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CatalogCallsToday",
                table: "ZikConnections",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CatalogLastCallAt",
                table: "ZikConnections",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CatalogPausedUntil",
                table: "ZikConnections",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ExplorerBaselineAt",
                table: "ZikConnections",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ExplorerCategoryIndex",
                table: "ZikConnections",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "ExplorerEnabled",
                table: "ZikConnections",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "ExplorerLastError",
                table: "ZikConnections",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ExplorerPage",
                table: "ZikConnections",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "ExplorerPageFailures",
                table: "ZikConnections",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "ExplorerSearchesLeftAtStart",
                table: "ZikConnections",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ExplorerSweepFinishedAt",
                table: "ZikConnections",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ExplorerSweepStartedAt",
                table: "ZikConnections",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SupplierCheckedAt",
                table: "TrendingItems",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "SupplierInStock",
                table: "TrendingItems",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "SupplierPrime",
                table: "TrendingItems",
                type: "boolean",
                nullable: true);

            // Hàng chờ tìm hàng Amazon (CatalogRunner): sản phẩm chưa có mã nguồn, xếp theo điểm.
            migrationBuilder.Sql("CREATE INDEX IF NOT EXISTS \"IX_TrendingItems_AmazonQueue\" ON \"TrendingItems\" (\"Score\" DESC NULLS LAST) WHERE \"SupplierItemId\" IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS \"IX_TrendingItems_AmazonQueue\";");

            migrationBuilder.DropColumn(
                name: "CatalogCallsDate",
                table: "ZikConnections");

            migrationBuilder.DropColumn(
                name: "CatalogCallsToday",
                table: "ZikConnections");

            migrationBuilder.DropColumn(
                name: "CatalogLastCallAt",
                table: "ZikConnections");

            migrationBuilder.DropColumn(
                name: "CatalogPausedUntil",
                table: "ZikConnections");

            migrationBuilder.DropColumn(
                name: "ExplorerBaselineAt",
                table: "ZikConnections");

            migrationBuilder.DropColumn(
                name: "ExplorerCategoryIndex",
                table: "ZikConnections");

            migrationBuilder.DropColumn(
                name: "ExplorerEnabled",
                table: "ZikConnections");

            migrationBuilder.DropColumn(
                name: "ExplorerLastError",
                table: "ZikConnections");

            migrationBuilder.DropColumn(
                name: "ExplorerPage",
                table: "ZikConnections");

            migrationBuilder.DropColumn(
                name: "ExplorerPageFailures",
                table: "ZikConnections");

            migrationBuilder.DropColumn(
                name: "ExplorerSearchesLeftAtStart",
                table: "ZikConnections");

            migrationBuilder.DropColumn(
                name: "ExplorerSweepFinishedAt",
                table: "ZikConnections");

            migrationBuilder.DropColumn(
                name: "ExplorerSweepStartedAt",
                table: "ZikConnections");

            migrationBuilder.DropColumn(
                name: "SupplierCheckedAt",
                table: "TrendingItems");

            migrationBuilder.DropColumn(
                name: "SupplierInStock",
                table: "TrendingItems");

            migrationBuilder.DropColumn(
                name: "SupplierPrime",
                table: "TrendingItems");
        }
    }
}

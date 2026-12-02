using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EbayManager.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSupplierPriceHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "SupplierPreviousPrice",
                table: "TrendingItems",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SupplierPriceAt",
                table: "TrendingItems",
                type: "timestamp with time zone",
                nullable: true);

            // Dòng cũ: giá nguồn lấy lúc thấy lần cuối (gần đúng nhất có được).
            migrationBuilder.Sql("UPDATE \"TrendingItems\" SET \"SupplierPriceAt\" = \"LastSeenAt\" WHERE \"SupplierPrice\" IS NOT NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SupplierPreviousPrice",
                table: "TrendingItems");

            migrationBuilder.DropColumn(
                name: "SupplierPriceAt",
                table: "TrendingItems");
        }
    }
}

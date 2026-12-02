using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EbayManager.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderMoneyAndAdDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "PaymentHoldAmount",
                table: "EbayOrders",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PaymentHoldExpectedRelease",
                table: "EbayOrders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentHoldState",
                table: "EbayOrders",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SalesRecordReference",
                table: "EbayOrders",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "SoldViaAdCampaign",
                table: "EbayOrderLines",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VariationSummary",
                table: "EbayOrderLines",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PaymentHoldAmount",
                table: "EbayOrders");

            migrationBuilder.DropColumn(
                name: "PaymentHoldExpectedRelease",
                table: "EbayOrders");

            migrationBuilder.DropColumn(
                name: "PaymentHoldState",
                table: "EbayOrders");

            migrationBuilder.DropColumn(
                name: "SalesRecordReference",
                table: "EbayOrders");

            migrationBuilder.DropColumn(
                name: "SoldViaAdCampaign",
                table: "EbayOrderLines");

            migrationBuilder.DropColumn(
                name: "VariationSummary",
                table: "EbayOrderLines");
        }
    }
}

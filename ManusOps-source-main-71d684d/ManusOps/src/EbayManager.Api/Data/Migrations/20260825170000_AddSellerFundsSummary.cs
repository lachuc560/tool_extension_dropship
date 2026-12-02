using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EbayManager.Api.Data.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20260825170000_AddSellerFundsSummary")]
    public class AddSellerFundsSummary : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "TotalFunds",
                table: "EbayAccounts",
                type: "numeric(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "AvailableFunds",
                table: "EbayAccounts",
                type: "numeric(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ProcessingFunds",
                table: "EbayAccounts",
                type: "numeric(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "OnHoldFunds",
                table: "EbayAccounts",
                type: "numeric(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FundsCurrency",
                table: "EbayAccounts",
                type: "character varying(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "FundsSyncedAt",
                table: "EbayAccounts",
                type: "timestamp with time zone",
                nullable: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "TotalFunds", table: "EbayAccounts");
            migrationBuilder.DropColumn(name: "AvailableFunds", table: "EbayAccounts");
            migrationBuilder.DropColumn(name: "ProcessingFunds", table: "EbayAccounts");
            migrationBuilder.DropColumn(name: "OnHoldFunds", table: "EbayAccounts");
            migrationBuilder.DropColumn(name: "FundsCurrency", table: "EbayAccounts");
            migrationBuilder.DropColumn(name: "FundsSyncedAt", table: "EbayAccounts");
        }
    }
}

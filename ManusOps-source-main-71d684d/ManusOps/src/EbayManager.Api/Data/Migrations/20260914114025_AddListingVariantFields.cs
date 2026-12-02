using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EbayManager.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddListingVariantFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Description",
                table: "Listings",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImageOrderJson",
                table: "Listings",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Title",
                table: "Listings",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "VariantGeneratedAt",
                table: "Listings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "VariantSeed",
                table: "Listings",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "VariantSource",
                table: "Listings",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ListingStyleHint",
                table: "EbayAccounts",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Description",
                table: "Listings");

            migrationBuilder.DropColumn(
                name: "ImageOrderJson",
                table: "Listings");

            migrationBuilder.DropColumn(
                name: "Title",
                table: "Listings");

            migrationBuilder.DropColumn(
                name: "VariantGeneratedAt",
                table: "Listings");

            migrationBuilder.DropColumn(
                name: "VariantSeed",
                table: "Listings");

            migrationBuilder.DropColumn(
                name: "VariantSource",
                table: "Listings");

            migrationBuilder.DropColumn(
                name: "ListingStyleHint",
                table: "EbayAccounts");
        }
    }
}

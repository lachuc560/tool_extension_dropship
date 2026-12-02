using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EbayManager.Api.Data.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20260821180000_AddCatalogChannelsAndTemplates")]
    public class AddCatalogChannelsAndTemplates : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SourceProducts_TeamId_Source_SourceProductId",
                table: "SourceProducts");

            migrationBuilder.AddColumn<string>(
                name: "Channel",
                table: "SourceProducts",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Dropship");

            migrationBuilder.AddColumn<string>(
                name: "PodKind",
                table: "SourceProducts",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.AddColumn<string>(
                name: "Channel",
                table: "Products",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Dropship");

            migrationBuilder.AddColumn<string>(
                name: "PodKind",
                table: "Products",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.AddColumn<Guid>(
                name: "ListingTemplateId",
                table: "Products",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Channel",
                table: "Listings",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Dropship");

            migrationBuilder.AddColumn<Guid>(
                name: "ListingTemplateId",
                table: "Listings",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ListingTemplates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TeamId = table.Column<Guid>(type: "uuid", nullable: false),
                    Channel = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    PodKind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    TitlePattern = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    DescriptionPattern = table.Column<string>(type: "text", nullable: false),
                    MarketplaceId = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    DefaultCategoryId = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    AspectsJson = table.Column<string>(type: "text", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ListingTemplates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ListingTemplates_Teams_TeamId",
                        column: x => x.TeamId,
                        principalTable: "Teams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SourceProducts_TeamId_Channel",
                table: "SourceProducts",
                columns: new[] { "TeamId", "Channel" });

            migrationBuilder.CreateIndex(
                name: "IX_SourceProducts_TeamId_Source_SourceProductId_Channel",
                table: "SourceProducts",
                columns: new[] { "TeamId", "Source", "SourceProductId", "Channel" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Products_TeamId_Channel",
                table: "Products",
                columns: new[] { "TeamId", "Channel" });

            migrationBuilder.CreateIndex(
                name: "IX_Products_ListingTemplateId",
                table: "Products",
                column: "ListingTemplateId");

            migrationBuilder.CreateIndex(
                name: "IX_Listings_TeamId_Channel",
                table: "Listings",
                columns: new[] { "TeamId", "Channel" });

            migrationBuilder.CreateIndex(
                name: "IX_ListingTemplates_TeamId_Channel_PodKind",
                table: "ListingTemplates",
                columns: new[] { "TeamId", "Channel", "PodKind" });

            migrationBuilder.AddForeignKey(
                name: "FK_Products_ListingTemplates_ListingTemplateId",
                table: "Products",
                column: "ListingTemplateId",
                principalTable: "ListingTemplates",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Products_ListingTemplates_ListingTemplateId",
                table: "Products");

            migrationBuilder.DropTable(name: "ListingTemplates");

            migrationBuilder.DropIndex(name: "IX_SourceProducts_TeamId_Channel", table: "SourceProducts");
            migrationBuilder.DropIndex(name: "IX_SourceProducts_TeamId_Source_SourceProductId_Channel", table: "SourceProducts");
            migrationBuilder.DropIndex(name: "IX_Products_TeamId_Channel", table: "Products");
            migrationBuilder.DropIndex(name: "IX_Products_ListingTemplateId", table: "Products");
            migrationBuilder.DropIndex(name: "IX_Listings_TeamId_Channel", table: "Listings");

            migrationBuilder.DropColumn(name: "Channel", table: "SourceProducts");
            migrationBuilder.DropColumn(name: "PodKind", table: "SourceProducts");
            migrationBuilder.DropColumn(name: "Channel", table: "Products");
            migrationBuilder.DropColumn(name: "PodKind", table: "Products");
            migrationBuilder.DropColumn(name: "ListingTemplateId", table: "Products");
            migrationBuilder.DropColumn(name: "Channel", table: "Listings");
            migrationBuilder.DropColumn(name: "ListingTemplateId", table: "Listings");

            migrationBuilder.CreateIndex(
                name: "IX_SourceProducts_TeamId_Source_SourceProductId",
                table: "SourceProducts",
                columns: new[] { "TeamId", "Source", "SourceProductId" },
                unique: true);
        }
    }
}

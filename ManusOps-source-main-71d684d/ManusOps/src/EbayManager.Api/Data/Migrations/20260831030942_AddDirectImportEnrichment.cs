using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EbayManager.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddDirectImportEnrichment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SourceProducts_TeamId_Source_SourceProductId_Channel",
                table: "SourceProducts");

            migrationBuilder.AddColumn<string>(
                name: "Fingerprint",
                table: "SourceProducts",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "ItemSpecificsJson",
                table: "SourceProducts",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "AiAppliedAt",
                table: "Products",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AiProcessingError",
                table: "Products",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AiProcessingStatus",
                table: "Products",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Ready");

            migrationBuilder.AddColumn<string>(
                name: "AiSuggestedAspectsJson",
                table: "Products",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "AiSuggestedAt",
                table: "Products",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AiSuggestedDescription",
                table: "Products",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AiSuggestedTitle",
                table: "Products",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AiSuggestionSource",
                table: "Products",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AiWarningsJson",
                table: "Products",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ContentReviewedAt",
                table: "Products",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImageProcessingError",
                table: "Products",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImageProcessingStatus",
                table: "Products",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Ready");

            // Sản phẩm đã tồn tại đã đi qua luồng duyệt thủ công cũ; không khóa listing của chúng.
            migrationBuilder.Sql("UPDATE \"Products\" SET \"ContentReviewedAt\" = \"UpdatedAt\" WHERE \"ContentReviewedAt\" IS NULL;");

            migrationBuilder.CreateIndex(
                name: "IX_SourceProducts_TeamId_Fingerprint",
                table: "SourceProducts",
                columns: new[] { "TeamId", "Fingerprint" });

            migrationBuilder.CreateIndex(
                name: "IX_SourceProducts_TeamId_Source_SourceProductId_Channel",
                table: "SourceProducts",
                columns: new[] { "TeamId", "Source", "SourceProductId", "Channel" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SourceProducts_TeamId_Fingerprint",
                table: "SourceProducts");

            migrationBuilder.DropIndex(
                name: "IX_SourceProducts_TeamId_Source_SourceProductId_Channel",
                table: "SourceProducts");

            migrationBuilder.DropColumn(
                name: "Fingerprint",
                table: "SourceProducts");

            migrationBuilder.DropColumn(
                name: "ItemSpecificsJson",
                table: "SourceProducts");

            migrationBuilder.DropColumn(
                name: "AiAppliedAt",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "AiProcessingError",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "AiProcessingStatus",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "AiSuggestedAspectsJson",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "AiSuggestedAt",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "AiSuggestedDescription",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "AiSuggestedTitle",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "AiSuggestionSource",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "AiWarningsJson",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "ContentReviewedAt",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "ImageProcessingError",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "ImageProcessingStatus",
                table: "Products");

            migrationBuilder.CreateIndex(
                name: "IX_SourceProducts_TeamId_Source_SourceProductId_Channel",
                table: "SourceProducts",
                columns: new[] { "TeamId", "Source", "SourceProductId", "Channel" },
                unique: true);
        }
    }
}

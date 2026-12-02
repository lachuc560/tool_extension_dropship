using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EbayManager.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddAiStudio : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AiDescriptionDraftJson",
                table: "Products",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AiTitleOptionsJson",
                table: "Products",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "AiStudioSettings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TextProvider = table.Column<string>(type: "text", nullable: false),
                    TextModel = table.Column<string>(type: "text", nullable: true),
                    DailyTextLimit = table.Column<int>(type: "integer", nullable: false),
                    TextCallsDate = table.Column<DateOnly>(type: "date", nullable: true),
                    TextCallsToday = table.Column<int>(type: "integer", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AiStudioSettings", x => x.Id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AiStudioSettings");

            migrationBuilder.DropColumn(
                name: "AiDescriptionDraftJson",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "AiTitleOptionsJson",
                table: "Products");
        }
    }
}

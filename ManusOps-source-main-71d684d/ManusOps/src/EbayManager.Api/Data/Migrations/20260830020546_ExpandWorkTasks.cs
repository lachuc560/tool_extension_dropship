using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EbayManager.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ExpandWorkTasks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CreatedByUserId",
                table: "WorkTasks",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Department",
                table: "WorkTasks",
                type: "character varying(24)",
                maxLength: 24,
                nullable: false,
                defaultValue: "General");

            migrationBuilder.AddColumn<string>(
                name: "Description",
                table: "WorkTasks",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LinkedEntityReference",
                table: "WorkTasks",
                type: "character varying(240)",
                maxLength: 240,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Priority",
                table: "WorkTasks",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Normal");

            migrationBuilder.AddColumn<string>(
                name: "ResultNote",
                table: "WorkTasks",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "UpdatedAt",
                table: "WorkTasks",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "CURRENT_TIMESTAMP");

            migrationBuilder.CreateIndex(
                name: "IX_WorkTasks_CreatedByUserId_Status",
                table: "WorkTasks",
                columns: new[] { "CreatedByUserId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_WorkTasks_TeamId_Department_Status",
                table: "WorkTasks",
                columns: new[] { "TeamId", "Department", "Status" });

            migrationBuilder.AddForeignKey(
                name: "FK_WorkTasks_Teams_TeamId",
                table: "WorkTasks",
                column: "TeamId",
                principalTable: "Teams",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_WorkTasks_Users_CreatedByUserId",
                table: "WorkTasks",
                column: "CreatedByUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_WorkTasks_Teams_TeamId",
                table: "WorkTasks");

            migrationBuilder.DropForeignKey(
                name: "FK_WorkTasks_Users_CreatedByUserId",
                table: "WorkTasks");

            migrationBuilder.DropIndex(
                name: "IX_WorkTasks_CreatedByUserId_Status",
                table: "WorkTasks");

            migrationBuilder.DropIndex(
                name: "IX_WorkTasks_TeamId_Department_Status",
                table: "WorkTasks");

            migrationBuilder.DropColumn(
                name: "CreatedByUserId",
                table: "WorkTasks");

            migrationBuilder.DropColumn(
                name: "Department",
                table: "WorkTasks");

            migrationBuilder.DropColumn(
                name: "Description",
                table: "WorkTasks");

            migrationBuilder.DropColumn(
                name: "LinkedEntityReference",
                table: "WorkTasks");

            migrationBuilder.DropColumn(
                name: "Priority",
                table: "WorkTasks");

            migrationBuilder.DropColumn(
                name: "ResultNote",
                table: "WorkTasks");

            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                table: "WorkTasks");
        }
    }
}

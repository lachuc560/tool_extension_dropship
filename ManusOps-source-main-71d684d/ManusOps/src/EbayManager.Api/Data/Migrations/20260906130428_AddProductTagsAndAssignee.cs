using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EbayManager.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddProductTagsAndAssignee : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "AssigneeUserId",
                table: "Products",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TagsJson",
                table: "Products",
                type: "jsonb",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.CreateIndex(
                name: "IX_Products_AssigneeUserId",
                table: "Products",
                column: "AssigneeUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_Products_Users_AssigneeUserId",
                table: "Products",
                column: "AssigneeUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Products_Users_AssigneeUserId",
                table: "Products");

            migrationBuilder.DropIndex(
                name: "IX_Products_AssigneeUserId",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "AssigneeUserId",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "TagsJson",
                table: "Products");
        }
    }
}

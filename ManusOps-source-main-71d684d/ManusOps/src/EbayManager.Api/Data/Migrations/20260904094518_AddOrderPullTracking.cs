using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EbayManager.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderPullTracking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FulfillmentNote",
                table: "EbayOrders",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PulledAt",
                table: "EbayOrders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PulledByUserId",
                table: "EbayOrders",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_EbayOrders_PulledByUserId",
                table: "EbayOrders",
                column: "PulledByUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_EbayOrders_Users_PulledByUserId",
                table: "EbayOrders",
                column: "PulledByUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_EbayOrders_Users_PulledByUserId",
                table: "EbayOrders");

            migrationBuilder.DropIndex(
                name: "IX_EbayOrders_PulledByUserId",
                table: "EbayOrders");

            migrationBuilder.DropColumn(
                name: "FulfillmentNote",
                table: "EbayOrders");

            migrationBuilder.DropColumn(
                name: "PulledAt",
                table: "EbayOrders");

            migrationBuilder.DropColumn(
                name: "PulledByUserId",
                table: "EbayOrders");
        }
    }
}

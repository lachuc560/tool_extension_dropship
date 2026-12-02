using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EbayManager.Api.Data.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20260829170000_AddAlertReadReceipts")]
    public class AddAlertReadReceipts : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE \"AlertRules\" SET \"Channel\" = 'InApp' WHERE \"Channel\" <> 'InApp';");
            migrationBuilder.Sql("UPDATE \"AlertDeliveries\" SET \"Channel\" = 'InApp' WHERE \"Channel\" <> 'InApp';");

            migrationBuilder.CreateTable(
                name: "AlertReadReceipts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AlertDeliveryId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReadAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AlertReadReceipts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AlertReadReceipts_AlertDeliveries_AlertDeliveryId",
                        column: x => x.AlertDeliveryId,
                        principalTable: "AlertDeliveries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AlertReadReceipts_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AlertReadReceipts_AlertDeliveryId_UserId",
                table: "AlertReadReceipts",
                columns: new[] { "AlertDeliveryId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AlertReadReceipts_UserId_ReadAt",
                table: "AlertReadReceipts",
                columns: new[] { "UserId", "ReadAt" });
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "AlertReadReceipts");
        }
    }
}

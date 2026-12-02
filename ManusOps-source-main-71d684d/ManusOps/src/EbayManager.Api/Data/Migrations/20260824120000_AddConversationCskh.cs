using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EbayManager.Api.Data.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20260824120000_AddConversationCskh")]
    public class AddConversationCskh : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "State",
                table: "Conversations",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Open");

            migrationBuilder.AddColumn<Guid>(
                name: "AssigneeUserId",
                table: "Conversations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LastInboundAt",
                table: "Conversations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LastOutboundAt",
                table: "Conversations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Conversations_TeamId_State",
                table: "Conversations",
                columns: new[] { "TeamId", "State" });

            migrationBuilder.CreateIndex(
                name: "IX_Conversations_AssigneeUserId",
                table: "Conversations",
                column: "AssigneeUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_Conversations_Users_AssigneeUserId",
                table: "Conversations",
                column: "AssigneeUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            // Backfill mốc SLA từ tin nhắn đã có
            migrationBuilder.Sql("""
                UPDATE "Conversations" c SET "LastInboundAt" =
                  (SELECT MAX(m."SentAt") FROM "InboxMessages" m WHERE m."ConversationId" = c."Id" AND m."Direction" = 'Inbound');
                UPDATE "Conversations" c SET "LastOutboundAt" =
                  (SELECT MAX(m."SentAt") FROM "InboxMessages" m WHERE m."ConversationId" = c."Id" AND m."Direction" = 'Outbound');
                """);

            migrationBuilder.CreateTable(
                name: "Macros",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TeamId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Body = table.Column<string>(type: "text", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Macros", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Macros_TeamId_Name",
                table: "Macros",
                columns: new[] { "TeamId", "Name" });
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "Macros");
            migrationBuilder.DropForeignKey(name: "FK_Conversations_Users_AssigneeUserId", table: "Conversations");
            migrationBuilder.DropIndex(name: "IX_Conversations_TeamId_State", table: "Conversations");
            migrationBuilder.DropIndex(name: "IX_Conversations_AssigneeUserId", table: "Conversations");
            migrationBuilder.DropColumn(name: "State", table: "Conversations");
            migrationBuilder.DropColumn(name: "AssigneeUserId", table: "Conversations");
            migrationBuilder.DropColumn(name: "LastInboundAt", table: "Conversations");
            migrationBuilder.DropColumn(name: "LastOutboundAt", table: "Conversations");
        }
    }
}

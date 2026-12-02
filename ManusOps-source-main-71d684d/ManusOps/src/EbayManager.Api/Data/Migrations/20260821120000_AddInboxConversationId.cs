using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EbayManager.Api.Data.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20260821120000_AddInboxConversationId")]
    public partial class AddInboxConversationId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ExternalConversationId",
                table: "Conversations",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "ExternalMessageId",
                table: "InboxMessages",
                type: "character varying(120)",
                maxLength: 120,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(80)",
                oldMaxLength: 80);

            migrationBuilder.CreateIndex(
                name: "IX_Conversations_EbayAccountId_ExternalConversationId",
                table: "Conversations",
                columns: new[] { "EbayAccountId", "ExternalConversationId" },
                unique: true,
                filter: "\"ExternalConversationId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Conversations_EbayAccountId_ExternalConversationId",
                table: "Conversations");

            migrationBuilder.DropColumn(
                name: "ExternalConversationId",
                table: "Conversations");

            migrationBuilder.AlterColumn<string>(
                name: "ExternalMessageId",
                table: "InboxMessages",
                type: "character varying(80)",
                maxLength: 80,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(120)",
                oldMaxLength: 120);
        }
    }
}

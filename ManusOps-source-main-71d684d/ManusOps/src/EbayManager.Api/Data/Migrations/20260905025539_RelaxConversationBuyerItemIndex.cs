using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EbayManager.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class RelaxConversationBuyerItemIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Conversations_EbayAccountId_BuyerUsername_ItemId",
                table: "Conversations");

            migrationBuilder.CreateIndex(
                name: "IX_Conversations_EbayAccountId_BuyerUsername_ItemId",
                table: "Conversations",
                columns: new[] { "EbayAccountId", "BuyerUsername", "ItemId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Conversations_EbayAccountId_BuyerUsername_ItemId",
                table: "Conversations");

            migrationBuilder.CreateIndex(
                name: "IX_Conversations_EbayAccountId_BuyerUsername_ItemId",
                table: "Conversations",
                columns: new[] { "EbayAccountId", "BuyerUsername", "ItemId" },
                unique: true);
        }
    }
}

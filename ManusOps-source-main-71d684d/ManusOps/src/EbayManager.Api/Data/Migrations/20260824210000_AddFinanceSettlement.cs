using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EbayManager.Api.Data.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20260824210000_AddFinanceSettlement")]
    public class AddFinanceSettlement : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Payouts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TeamId = table.Column<Guid>(type: "uuid", nullable: false),
                    EbayAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    ExternalPayoutId = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Status = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    PayoutDate = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    TransactionCount = table.Column<int>(type: "integer", nullable: false),
                    SyncedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Payouts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Payouts_EbayAccounts_EbayAccountId",
                        column: x => x.EbayAccountId,
                        principalTable: "EbayAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SettlementTransactions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TeamId = table.Column<Guid>(type: "uuid", nullable: false),
                    EbayAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    ExternalTransactionId = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    ExternalPayoutId = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    ExternalOrderId = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    OrderId = table.Column<Guid>(type: "uuid", nullable: true),
                    TransactionType = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    FeeAmount = table.Column<decimal>(type: "numeric(18,2)", nullable: true),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    TransactionDate = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Memo = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    MatchStatus = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    MatchedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    SyncedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SettlementTransactions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SettlementTransactions_EbayAccounts_EbayAccountId",
                        column: x => x.EbayAccountId,
                        principalTable: "EbayAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SettlementTransactions_EbayOrders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "EbayOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Payouts_EbayAccountId_ExternalPayoutId",
                table: "Payouts",
                columns: new[] { "EbayAccountId", "ExternalPayoutId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Payouts_TeamId_PayoutDate",
                table: "Payouts",
                columns: new[] { "TeamId", "PayoutDate" });

            migrationBuilder.CreateIndex(
                name: "IX_SettlementTransactions_EbayAccountId_ExternalTransactionId",
                table: "SettlementTransactions",
                columns: new[] { "EbayAccountId", "ExternalTransactionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SettlementTransactions_TeamId_MatchStatus",
                table: "SettlementTransactions",
                columns: new[] { "TeamId", "MatchStatus" });

            migrationBuilder.CreateIndex(
                name: "IX_SettlementTransactions_OrderId",
                table: "SettlementTransactions",
                column: "OrderId");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "SettlementTransactions");
            migrationBuilder.DropTable(name: "Payouts");
        }
    }
}

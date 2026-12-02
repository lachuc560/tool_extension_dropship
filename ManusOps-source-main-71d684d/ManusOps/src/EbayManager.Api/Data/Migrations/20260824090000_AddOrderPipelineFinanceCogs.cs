using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EbayManager.Api.Data.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20260824090000_AddOrderPipelineFinanceCogs")]
    public class AddOrderPipelineFinanceCogs : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ---- EbayOrders: SLA + pipeline nội bộ + assignee + hold ----
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ShipByDate",
                table: "EbayOrders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DeliverByDate",
                table: "EbayOrders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PipelineStatus",
                table: "EbayOrders",
                type: "character varying(24)",
                maxLength: 24,
                nullable: false,
                defaultValue: "Unprocessed");

            migrationBuilder.AddColumn<Guid>(
                name: "AssigneeUserId",
                table: "EbayOrders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentHoldReason",
                table: "EbayOrders",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_EbayOrders_TeamId_PipelineStatus",
                table: "EbayOrders",
                columns: new[] { "TeamId", "PipelineStatus" });

            migrationBuilder.CreateIndex(
                name: "IX_EbayOrders_AssigneeUserId",
                table: "EbayOrders",
                column: "AssigneeUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_EbayOrders_Users_AssigneeUserId",
                table: "EbayOrders",
                column: "AssigneeUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            // ---- OrderFinances (1-1 với order) ----
            migrationBuilder.CreateTable(
                name: "OrderFinances",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemSubtotal = table.Column<decimal>(type: "numeric(18,2)", nullable: true),
                    ShippingPaidByBuyer = table.Column<decimal>(type: "numeric(18,2)", nullable: true),
                    TaxCollected = table.Column<decimal>(type: "numeric(18,2)", nullable: true),
                    Discount = table.Column<decimal>(type: "numeric(18,2)", nullable: true),
                    TotalReceived = table.Column<decimal>(type: "numeric(18,2)", nullable: true),
                    MarketplaceFee = table.Column<decimal>(type: "numeric(18,2)", nullable: true),
                    MarketplaceFeeSource = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "None"),
                    ShippingCostMarketplace = table.Column<decimal>(type: "numeric(18,2)", nullable: true),
                    ShippingCostSource = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "None"),
                    ProductionCost = table.Column<decimal>(type: "numeric(18,2)", nullable: true),
                    ProductionCostSource = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false, defaultValue: "None"),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderFinances", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrderFinances_EbayOrders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "EbayOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OrderFinances_OrderId",
                table: "OrderFinances",
                column: "OrderId",
                unique: true);

            // ---- CogsEntries (sổ giá vốn effective-dated) ----
            migrationBuilder.CreateTable(
                name: "CogsEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TeamId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    CostPrice = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    EffectiveFrom = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CogsEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CogsEntries_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CogsEntries_ProductId_EffectiveFrom",
                table: "CogsEntries",
                columns: new[] { "ProductId", "EffectiveFrom" });

            migrationBuilder.CreateIndex(
                name: "IX_CogsEntries_TeamId",
                table: "CogsEntries",
                column: "TeamId");

            // ---- WorkTasks (Việc của tôi) ----
            migrationBuilder.CreateTable(
                name: "WorkTasks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TeamId = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    LinkedEntityType = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    LinkedEntityId = table.Column<Guid>(type: "uuid", nullable: true),
                    AssigneeUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    Deadline = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkTasks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WorkTasks_Users_AssigneeUserId",
                        column: x => x.AssigneeUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WorkTasks_TeamId_Status",
                table: "WorkTasks",
                columns: new[] { "TeamId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_WorkTasks_AssigneeUserId_Status",
                table: "WorkTasks",
                columns: new[] { "AssigneeUserId", "Status" });

            // ---- AlertRules (engine chạy phase sau, schema dựng trước) ----
            migrationBuilder.CreateTable(
                name: "AlertRules",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TeamId = table.Column<Guid>(type: "uuid", nullable: false),
                    EventKey = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    ThresholdHours = table.Column<int>(type: "integer", nullable: true),
                    ThresholdCount = table.Column<int>(type: "integer", nullable: true),
                    Channel = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Template = table.Column<string>(type: "text", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AlertRules", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AlertRules_TeamId_EventKey",
                table: "AlertRules",
                columns: new[] { "TeamId", "EventKey" });
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "AlertRules");
            migrationBuilder.DropTable(name: "WorkTasks");
            migrationBuilder.DropTable(name: "CogsEntries");
            migrationBuilder.DropTable(name: "OrderFinances");

            migrationBuilder.DropForeignKey(name: "FK_EbayOrders_Users_AssigneeUserId", table: "EbayOrders");
            migrationBuilder.DropIndex(name: "IX_EbayOrders_TeamId_PipelineStatus", table: "EbayOrders");
            migrationBuilder.DropIndex(name: "IX_EbayOrders_AssigneeUserId", table: "EbayOrders");
            migrationBuilder.DropColumn(name: "ShipByDate", table: "EbayOrders");
            migrationBuilder.DropColumn(name: "DeliverByDate", table: "EbayOrders");
            migrationBuilder.DropColumn(name: "PipelineStatus", table: "EbayOrders");
            migrationBuilder.DropColumn(name: "AssigneeUserId", table: "EbayOrders");
            migrationBuilder.DropColumn(name: "PaymentHoldReason", table: "EbayOrders");
        }
    }
}

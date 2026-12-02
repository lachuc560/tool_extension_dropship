using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EbayManager.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class SellerWorkspaceOwnership : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_EbayCsvWorkspaces",
                table: "EbayCsvWorkspaces");

            migrationBuilder.DropIndex(
                name: "IX_EbayCsvProducts_TeamId_ExternalId",
                table: "EbayCsvProducts");

            migrationBuilder.AddColumn<Guid>(
                name: "CreatedByUserId",
                table: "ListingTemplates",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE "ListingTemplates" AS t
                SET "CreatedByUserId" = creation.owner
                FROM (
                    SELECT "EntityId", min("ActorUserId"::text)::uuid AS owner
                    FROM "AuditLogs"
                    WHERE "Action" = 'template.create' AND "EntityType" = 'ListingTemplate'
                    GROUP BY "EntityId"
                    HAVING count(DISTINCT "ActorUserId") = 1
                ) AS creation
                WHERE t."Id"::text = creation."EntityId"
                """);

            migrationBuilder.AddColumn<Guid>(
                name: "OwnerUserId",
                table: "EbayCsvWorkspaces",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "OwnerUserId",
                table: "EbayCsvProducts",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddPrimaryKey(
                name: "PK_EbayCsvWorkspaces",
                table: "EbayCsvWorkspaces",
                columns: new[] { "TeamId", "OwnerUserId" });

            migrationBuilder.CreateIndex(
                name: "IX_EbayCsvProducts_TeamId_OwnerUserId_ExternalId",
                table: "EbayCsvProducts",
                columns: new[] { "TeamId", "OwnerUserId", "ExternalId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_EbayCsvWorkspaces",
                table: "EbayCsvWorkspaces");

            migrationBuilder.DropIndex(
                name: "IX_EbayCsvProducts_TeamId_OwnerUserId_ExternalId",
                table: "EbayCsvProducts");

            migrationBuilder.DropColumn(
                name: "CreatedByUserId",
                table: "ListingTemplates");

            migrationBuilder.DropColumn(
                name: "OwnerUserId",
                table: "EbayCsvWorkspaces");

            migrationBuilder.DropColumn(
                name: "OwnerUserId",
                table: "EbayCsvProducts");

            migrationBuilder.AddPrimaryKey(
                name: "PK_EbayCsvWorkspaces",
                table: "EbayCsvWorkspaces",
                column: "TeamId");

            migrationBuilder.CreateIndex(
                name: "IX_EbayCsvProducts_TeamId_ExternalId",
                table: "EbayCsvProducts",
                columns: new[] { "TeamId", "ExternalId" },
                unique: true);
        }
    }
}
